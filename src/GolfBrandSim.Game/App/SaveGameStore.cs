using System.Text.Json;
using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Finance;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Infrastructure.Save;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Game.App;

/// <summary>What is in a save file.</summary>
public enum SaveStatus
{
    /// <summary>Nothing saved here.</summary>
    Empty,
    Ready,
    /// <summary>The main file is missing or damaged, but the save before it loaded.</summary>
    FromBackup,
    /// <summary>There is a save, but neither it nor its backup can be read.</summary>
    Damaged,
    /// <summary>Written by a newer version of the game.</summary>
    NewerVersion,
    /// <summary>Windows would not open the file (in use or no permission); the save itself may be fine.</summary>
    CannotOpen
}

/// <summary>The outcome of a load; there is a session only when the status is Ready or FromBackup.</summary>
public sealed record SaveLoadResult(SaveStatus Status, GameSession? Session);

/// <summary>
/// One save file. A save is written to a temporary file first and then swapped in, so a crash part-way leaves the old
/// save untouched, and the save it replaces is kept as a backup that loading falls back to.
/// </summary>
public sealed class SaveGameStore
{
    private readonly string _saveFilePath;
    private string BackupPath => _saveFilePath + ".bak";
    private string DamagedPath => _saveFilePath + ".damaged";
    private string TempPath => _saveFilePath + ".tmp";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    public SaveGameStore(string saveFilePath)
    {
        _saveFilePath = saveFilePath;
    }

    public bool HasSaveFile()
    {
        return File.Exists(_saveFilePath) || File.Exists(BackupPath);
    }

    /// <summary>When the file that a load with this status used was written.</summary>
    public DateTime? SavedAt(SaveStatus status)
    {
        var path = status == SaveStatus.FromBackup || !File.Exists(_saveFilePath) ? BackupPath : _saveFilePath;
        return File.Exists(path) ? File.GetLastWriteTime(path) : null;
    }

    public void Save(GameSession session)
    {
        var state = session.State;
        var data = new SaveGameData
        {
            SeasonYear = state.SeasonSchedule.Year,
            CurrentWeekNumber = state.CurrentWeekNumber,
            Brand = SerializeBrand(state.PlayerBrand),
            Golfers = state.Golfers.Select(SerializeGolfer).ToList(),
            Tournaments = state.SeasonSchedule.Tournaments.Select(SerializeTournament).ToList(),
            SeasonStandings = SerializeStandings(state.SeasonStandings),
            FinanceLedger = state.FinanceLedger.Entries.Select(SerializeFinanceEntry).ToList(),
            CompetitorBrands = state.CompetitorBrands.Select(SerializeCompetitorBrand).ToList(),
            RecentOffers = state.RecentOffers.Select(SerializeOffer).ToList(),
            NegotiationLockouts = state.NegotiationLockouts
                .Select(pair => new NegotiationLockoutSaveData { GolferId = pair.Key, ReturnWeek = pair.Value })
                .ToList(),
            RivalBids = state.RivalBids
                .Select(bid => new RivalBidSaveData
                {
                    GolferId = bid.GolferId,
                    RivalBrandId = bid.RivalBrandId,
                    BidFactor = bid.BidFactor,
                    AnswerByWeek = bid.AnswerByWeek
                })
                .ToList(),
            Notices = state.Notices.ToList(),
            History = state.History.ToList(),
            LastWeekResult = state.LastWeekResult is null ? null : SerializeLastWeek(state.LastWeekResult)
        };

        Directory.CreateDirectory(Path.GetDirectoryName(_saveFilePath)!);
        try
        {
            using (var stream = new FileStream(TempPath, FileMode.Create, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, data, JsonOptions);
                stream.Flush(flushToDisk: true);
            }

            SwapIn();
        }
        catch
        {
            TryDelete(TempPath);
            throw;
        }
    }

    /// <summary>Puts the finished temporary file in place, keeping the save it replaces.</summary>
    private void SwapIn()
    {
        switch (Read(_saveFilePath).Status)
        {
            case SaveStatus.Empty:
                File.Move(TempPath, _saveFilePath);
                break;
            case SaveStatus.Damaged:
                // Set it aside; it must not replace a backup that may be the only good copy.
                File.Move(_saveFilePath, DamagedPath, overwrite: true);
                File.Move(TempPath, _saveFilePath);
                break;
            default:
                File.Replace(TempPath, _saveFilePath, BackupPath, ignoreMetadataErrors: true);
                break;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only a leftover temporary file; the next save overwrites it.
        }
    }

    /// <summary>Loads the save, or its backup if the save is missing or damaged. Changes nothing on disk.</summary>
    public SaveLoadResult Load()
    {
        var main = Read(_saveFilePath);
        if (main.Status is not (SaveStatus.Empty or SaveStatus.Damaged))
            return main;

        var backup = Read(BackupPath);
        return backup.Status switch
        {
            SaveStatus.Ready => backup with { Status = SaveStatus.FromBackup },
            SaveStatus.Empty => main,
            _ => backup
        };
    }

    public bool TryLoad(out GameSession session)
    {
        session = Load().Session!;
        return session is not null;
    }

    private static SaveLoadResult Read(string path)
    {
        if (!File.Exists(path))
            return new SaveLoadResult(SaveStatus.Empty, null);

        try
        {
            var data = JsonSerializer.Deserialize<SaveGameData>(File.ReadAllText(path), JsonOptions);
            if (data is { Version: > SaveGameData.CurrentVersion })
                return new SaveLoadResult(SaveStatus.NewerVersion, null);

            // Every real save has a field and a schedule; valid JSON without them is not a game.
            return data is null || data.Golfers.Count == 0 || data.Tournaments.Count == 0
                ? new SaveLoadResult(SaveStatus.Damaged, null)
                : new SaveLoadResult(SaveStatus.Ready, DeserializeSession(data));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new SaveLoadResult(SaveStatus.CannotOpen, null);
        }
        catch (Exception)
        {
            // Damage can break the JSON or any of the rules the game's own types check.
            return new SaveLoadResult(SaveStatus.Damaged, null);
        }
    }

    private static GameSession DeserializeSession(SaveGameData data)
    {
        var golfers = data.Golfers.Select(DeserializeGolfer).ToList();
        var golferMap = golfers.ToDictionary(g => g.Id);

        var brand = DeserializeBrand(data.Brand);
        var financeLedger = new FinanceLedger();
        foreach (var entry in data.FinanceLedger)
            financeLedger.Add(DeserializeFinanceEntry(entry));

        var tournaments = data.Tournaments.Select(DeserializeTournament).ToList();
        var schedule = new SeasonSchedule(data.SeasonYear, tournaments);

        var state = new GameState(brand, golfers, schedule, financeLedger);

        foreach (var competitorData in data.CompetitorBrands)
            state.CompetitorBrands.Add(DeserializeCompetitorBrand(competitorData));

        RivalBrands.AddMissing(state);

        foreach (var season in data.History)
            state.History.Add(season);

        foreach (var offerData in data.RecentOffers)
            state.RecentOffers.Add(DeserializeOffer(offerData));

        foreach (var lockout in data.NegotiationLockouts)
            state.NegotiationLockouts[lockout.GolferId] = lockout.ReturnWeek;

        foreach (var bid in data.RivalBids)
            state.RivalBids.Add(new RivalBid(bid.GolferId, bid.RivalBrandId, bid.BidFactor, bid.AnswerByWeek));

        foreach (var notice in data.Notices)
            state.Notices.Add(notice);

        // Restore standings
        RestoreStandings(state.SeasonStandings, data.SeasonStandings);

        // Rebuild last week result if available
        WeekSimulationResult? lastWeekResult = null;
        if (data.LastWeekResult is not null)
        {
            var tournData = data.Tournaments.FirstOrDefault(t => t.WeekNumber == data.LastWeekResult.WeekNumber);
            if (tournData is not null)
                lastWeekResult = DeserializeLastWeek(data.LastWeekResult, golferMap, tournData);
        }

        state.RestoreProgress(data.CurrentWeekNumber, lastWeekResult);

        var seed = Environment.TickCount;
        ITournamentSimulator simulator = new TournamentSimulator(seed);
        var competitorService = new CompetitorSponsorshipService(new Random(seed + 17));
        var negotiationService = new ContractNegotiationService(new Random(seed + 31));
        return new GameSession(state, new WeeklyGameLoop(simulator, competitorService), negotiationService, new Random(seed + 47));
    }

    private static void RestoreStandings(SeasonStandings standings, StandingsSaveData data)
    {
        foreach (var (idStr, statsData) in data.Stats)
        {
            if (Guid.TryParse(idStr, out var id))
            {
                standings.RestoreStats(
                    id,
                    statsData.Points,
                    statsData.Wins,
                    statsData.Top10s,
                    statsData.Earnings,
                    statsData.EventsPlayed,
                    statsData.CutsMade,
                    statsData.MajorWins,
                    statsData.BestFinish,
                    statsData.LastFinish);
            }
        }
    }

    private static WeekSimulationResult DeserializeLastWeek(LastWeekSaveData data, Dictionary<Guid, Golfer> golferMap, TournamentSaveData tournData)
    {
        var tournament = DeserializeTournament(tournData);
        var standings = data.TournamentResult?.Standings
            .Where(s => golferMap.ContainsKey(s.GolferId))
            .Select(s => new TournamentStanding(golferMap[s.GolferId], s.Place, s.RoundScores, s.MadeCut, s.PrizeMoney))
            .ToList() ?? [];
        var tournResult = new TournamentResult(tournament, standings, data.TournamentResult?.CutScore ?? 0);

        return new WeekSimulationResult(
            data.WeekNumber,
            tournResult,
            data.ProductProfit,
            data.SponsorshipIncome,
            data.OperatingExpense,
            data.NetCashChange,
            data.EndingCashBalance,
            []);
    }

    private static BrandSaveData SerializeBrand(Brand brand)
    {
        return new BrandSaveData
        {
            Id = brand.Id,
            Name = brand.Name,
            Specialization = brand.Specialization,
            CashBalance = brand.CashBalance,
            Exposure = brand.Exposure,
            Products = brand.Products.Select(p => new ProductSaveData
            {
                Name = p.Name,
                Category = p.Category,
                WeeklyRevenueBase = p.WeeklyRevenueBase,
                MarginRate = p.MarginRate,
                IsActive = p.IsActive,
                QualityTier = p.QualityTier,
                Equipment = p.Equipment is not { } line ? null : new EquipmentLineSaveData
                {
                    DesignId = line.DesignId,
                    Type = line.Type,
                    Price = line.Price,
                    UnitCost = line.UnitCost,
                    SalesScore = line.SalesScore,
                    Skills = line.Skills,
                    Conforming = line.Conforming,
                    Durability = line.Durability,
                    LaunchWeek = line.LaunchWeek,
                    ToolingCost = line.ToolingCost,
                    UnitsLastWeek = line.UnitsLastWeek,
                    SkinId = line.SkinId
                }
            }).ToList(),
            Buzz = brand.Buzz,
            CompletedTechs = brand.Lab.Completed.ToList(),
            ActiveResearch = brand.Lab.Active.Select(p => new ResearchProjectSaveData { TechId = p.TechId, WeeksLeft = p.WeeksLeft }).ToList(),
            Designs = brand.Designs.Select(d => new DesignSaveData
            {
                Id = d.Id,
                Name = d.Name,
                Type = d.Type,
                CreatedWeek = d.CreatedWeek,
                Head = d.Head,
                Ball = d.Ball,
                SkinId = d.SkinId
            }).ToList(),
            Packs = brand.Packs,
            FanPoints = brand.FanPoints,
            OwnedSkins = brand.OwnedSkins.ToList(),
            SeasonWins = brand.SeasonWins,
            SeasonMajors = brand.SeasonMajors,
            SeasonTopTens = brand.SeasonTopTens,
            Loans = brand.Loans.ToList(),
            WeeksOverdrawn = brand.WeeksOverdrawn,
            ResearchTracks = brand.ResearchTracks.Select(r => new ResearchSaveData
            {
                Category = r.Category,
                ProgressPoints = r.ProgressPoints,
                UnlockThreshold = r.UnlockThreshold,
                IsUnlocked = r.IsUnlocked
            }).ToList(),
            Contracts = brand.Contracts.Select(c => new ContractSaveData
            {
                GolferId = c.GolferId,
                ContractName = c.ContractName,
                WinningsShareRate = c.WinningsShareRate,
                AnnualRetainer = c.AnnualRetainer,
                StartWeek = c.StartWeek,
                EndWeek = c.EndWeek
            }).ToList()
        };
    }

    private static Brand DeserializeBrand(BrandSaveData data)
    {
        var products = data.Products.Select(p =>
            new BrandProduct(p.Name, p.Category, p.WeeklyRevenueBase, p.MarginRate, p.IsActive, p.QualityTier)
            {
                Equipment = p.Equipment is not { } e ? null : new EquipmentLine(e.DesignId, e.Type, e.Price, e.UnitCost,
                    e.SalesScore, e.Skills, e.Conforming, e.Durability, e.LaunchWeek, e.ToolingCost)
                {
                    UnitsLastWeek = e.UnitsLastWeek,
                    SkinId = e.SkinId
                }
            });

        var research = data.ResearchTracks.Select(r =>
        {
            var track = new ResearchState(r.Category, r.UnlockThreshold, r.IsUnlocked);
            if (!r.IsUnlocked && r.ProgressPoints > 0)
                track.Advance(r.ProgressPoints);
            return track;
        });

        var contracts = data.Contracts.Select(c =>
            new SponsorshipContract(c.GolferId, c.ContractName, c.WinningsShareRate, c.AnnualRetainer, c.StartWeek, c.EndWeek));

        var brand = new Brand(data.Id, data.Name, data.Specialization, data.CashBalance, products, research, contracts);
        brand.RestoreExposure(data.Exposure);
        brand.SetBuzz(data.Buzz);
        brand.AddResults(data.SeasonWins, data.SeasonMajors, data.SeasonTopTens);
        brand.RestoreWeeksOverdrawn(data.WeeksOverdrawn);
        foreach (var loan in data.Loans)
            brand.Loans.Add(loan);
        foreach (var tech in data.CompletedTechs)
            brand.Lab.Completed.Add(tech);
        foreach (var project in data.ActiveResearch)
            brand.Lab.Active.Add(new ResearchProject(project.TechId, project.WeeksLeft));
        foreach (var design in data.Designs)
            brand.Designs.Add(new ProductDesign(design.Id, design.Name, design.Type, design.Head, design.Ball, design.CreatedWeek)
            {
                SkinId = design.SkinId
            });
        brand.AddPacks(data.Packs);
        brand.AddFanPoints(data.FanPoints);
        foreach (var skin in data.OwnedSkins)
            brand.AddSkin(skin);

        // Saves from before the lab: an equipment brand can still design drivers.
        if (brand.EquipmentUnlocked)
            brand.Lab.Completed.Add(TechTree.DriverDesign);
        return brand;
    }

    private static GolferSaveData SerializeGolfer(Golfer g) => new()
    {
        Id = g.Id, FullName = g.FullName, CountryCode = g.CountryCode, Age = g.Age,
        DrivingDistance = g.DrivingDistance, DrivingAccuracy = g.DrivingAccuracy,
        Approach = g.Approach, ShortGame = g.ShortGame, Putting = g.Putting,
        Mentality = g.Mentality, Consistency = g.Consistency,
        Popularity = g.Popularity, Marketability = g.Marketability, Potential = g.Potential
    };

    private static Golfer DeserializeGolfer(GolferSaveData d) =>
        new(d.Id, d.FullName, d.CountryCode, d.Age, d.DrivingDistance, d.DrivingAccuracy,
            d.Approach, d.ShortGame, d.Putting, d.Mentality, d.Consistency, d.Popularity, d.Marketability, PotentialOf(d));

    /// <summary>The saved potential; for an older save, one rolled from the golfer's id so every load agrees.</summary>
    private static int PotentialOf(GolferSaveData d)
    {
        if (d.Potential is { } saved)
            return saved;

        var golfer = new Golfer(d.Id, d.FullName, d.CountryCode, d.Age, d.DrivingDistance, d.DrivingAccuracy,
            d.Approach, d.ShortGame, d.Putting, d.Mentality, d.Consistency, d.Popularity, d.Marketability);
        return GolferDevelopment.RollPotential(d.Age, golfer.Overall, new Random(BitConverter.ToInt32(d.Id.ToByteArray(), 0)));
    }

    private static TournamentSaveData SerializeTournament(Tournament t) => new()
    {
        WeekNumber = t.WeekNumber, Name = t.Name, VenueName = t.VenueName,
        Type = t.Type, Purse = t.Purse, FieldSize = t.FieldSize,
        CourseProfile = new CourseProfileSaveData
        {
            DistanceDemand = t.CourseProfile.DistanceDemand,
            AccuracyDemand = t.CourseProfile.AccuracyDemand,
            ApproachDemand = t.CourseProfile.ApproachDemand,
            ShortGameDemand = t.CourseProfile.ShortGameDemand,
            PuttingDemand = t.CourseProfile.PuttingDemand,
            Difficulty = t.CourseProfile.Difficulty,
            Volatility = t.CourseProfile.Volatility
        }
    };

    private static Tournament DeserializeTournament(TournamentSaveData d)
    {
        var profile = new CourseProfile(d.CourseProfile.DistanceDemand, d.CourseProfile.AccuracyDemand,
            d.CourseProfile.ApproachDemand, d.CourseProfile.ShortGameDemand, d.CourseProfile.PuttingDemand,
            d.CourseProfile.Difficulty, d.CourseProfile.Volatility);
        return new Tournament(d.WeekNumber, d.Name, d.VenueName, d.Type, d.Purse, d.FieldSize, profile);
    }

    private static StandingsSaveData SerializeStandings(SeasonStandings standings)
    {
        var data = new StandingsSaveData();
        foreach (var (id, stats) in standings.Stats)
        {
            data.Stats[id.ToString()] = new GolferStatsSaveData
            {
                Points = stats.Points,
                Wins = stats.Wins,
                Top10s = stats.Top10s,
                Earnings = stats.Earnings,
                EventsPlayed = stats.EventsPlayed,
                CutsMade = stats.CutsMade,
                MajorWins = stats.MajorWins,
                BestFinish = stats.BestFinish,
                LastFinish = stats.LastFinish
            };
        }
        return data;
    }

    private static CompetitorBrandSaveData SerializeCompetitorBrand(CompetitorBrand brand) => new()
    {
        Id = brand.Id,
        Name = brand.Name,
        Specialization = brand.Specialization,
        AggressionLevel = brand.AggressionLevel,
        SponsoredGolferIds = brand.SponsoredGolferIds.ToList(),
        DealEnds = brand.Deals.ToDictionary(d => d.Key, d => d.Value),
        Cash = brand.Cash,
        Exposure = brand.Exposure
    };

    private static CompetitorBrand DeserializeCompetitorBrand(CompetitorBrandSaveData data)
    {
        // Rivals had no economy before save version 6; give them the starting cash so the race is fair.
        var brand = new CompetitorBrand(data.Id, data.Name, data.Specialization, data.AggressionLevel,
            data.Cash ?? BrandValueService.RivalStartingCash, data.Exposure);
        foreach (var golferId in data.SponsoredGolferIds)
            brand.SignGolfer(golferId, data.DealEnds.GetValueOrDefault(golferId));
        return brand;
    }

    private static ContractOfferSaveData SerializeOffer(ContractOffer offer) => new()
    {
        Id = offer.Id,
        GolferId = offer.GolferId,
        SigningBonus = offer.SigningBonus,
        WeeklyRetainer = offer.WeeklyRetainer,
        WinningsShareRate = offer.WinningsShareRate,
        DurationWeeks = offer.DurationWeeks,
        CreatedWeek = offer.CreatedWeek,
        Status = offer.Status
    };

    private static ContractOffer DeserializeOffer(ContractOfferSaveData data)
    {
        var offer = new ContractOffer(
            data.Id,
            data.GolferId,
            data.SigningBonus,
            data.WeeklyRetainer,
            data.WinningsShareRate,
            data.DurationWeeks,
            data.CreatedWeek);

        switch (data.Status)
        {
            case ContractOfferStatus.Accepted:
                offer.Accept();
                break;
            case ContractOfferStatus.Rejected:
                offer.Reject();
                break;
            case ContractOfferStatus.Expired:
                offer.Expire();
                break;
        }

        return offer;
    }

    private static FinanceEntrySaveData SerializeFinanceEntry(FinanceEntry e) => new()
    {
        WeekNumber = e.WeekNumber, Type = e.Type.ToString(),
        Description = e.Description, Amount = e.Amount
    };

    private static FinanceEntry DeserializeFinanceEntry(FinanceEntrySaveData d)
    {
        Enum.TryParse<FinanceEntryType>(d.Type, out var type);
        return new FinanceEntry(d.WeekNumber, type, d.Description, d.Amount);
    }

    private static LastWeekSaveData SerializeLastWeek(WeekSimulationResult result)
    {
        return new LastWeekSaveData
        {
            WeekNumber = result.WeekNumber,
            ProductProfit = result.ProductProfit,
            SponsorshipIncome = result.SponsorshipIncome,
            OperatingExpense = result.OperatingExpense,
            NetCashChange = result.NetCashChange,
            EndingCashBalance = result.EndingCashBalance,
            TournamentResult = new TournamentResultSaveData
            {
                TournamentName = result.TournamentResult.Tournament.Name,
                CutScore = result.TournamentResult.CutScore,
                Standings = result.TournamentResult.Standings.Select(s => new StandingSaveData
                {
                    GolferId = s.Golfer.Id,
                    Place = s.Place,
                    RoundScores = s.RoundScores.ToList(),
                    MadeCut = s.MadeCut,
                    PrizeMoney = s.PrizeMoney
                }).ToList()
            }
        };
    }
}
