using System.Text.Json;
using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Finance;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Infrastructure.Save;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Game.App;

public sealed class SaveGameStore
{
    private readonly string _saveFilePath;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    public SaveGameStore(string? saveFilePath = null)
    {
        _saveFilePath = saveFilePath ?? BuildDefaultPath();
    }

    public bool HasSaveFile()
    {
        return File.Exists(_saveFilePath);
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
            LastWeekResult = state.LastWeekResult is null ? null : SerializeLastWeek(state.LastWeekResult)
        };

        Directory.CreateDirectory(Path.GetDirectoryName(_saveFilePath)!);
        var json = JsonSerializer.Serialize(data, JsonOptions);
        File.WriteAllText(_saveFilePath, json);
    }

    public bool TryLoad(out GameSession session)
    {
        session = null!;

        if (!File.Exists(_saveFilePath))
            return false;

        try
        {
            var json = File.ReadAllText(_saveFilePath);
            var data = JsonSerializer.Deserialize<SaveGameData>(json, JsonOptions);
            if (data is null)
                return false;

            session = DeserializeSession(data);
            return true;
        }
        catch
        {
            return false;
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
        return new GameSession(state, new WeeklyGameLoop(simulator, competitorService), negotiationService);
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
        Popularity = g.Popularity, Marketability = g.Marketability
    };

    private static Golfer DeserializeGolfer(GolferSaveData d) =>
        new(d.Id, d.FullName, d.CountryCode, d.Age, d.DrivingDistance, d.DrivingAccuracy,
            d.Approach, d.ShortGame, d.Putting, d.Mentality, d.Consistency, d.Popularity, d.Marketability);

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
        Cash = brand.Cash,
        Exposure = brand.Exposure
    };

    private static CompetitorBrand DeserializeCompetitorBrand(CompetitorBrandSaveData data)
    {
        // Rivals had no economy before save version 6; give them the starting cash so the race is fair.
        var brand = new CompetitorBrand(data.Id, data.Name, data.Specialization, data.AggressionLevel,
            data.Cash ?? BrandValueService.RivalStartingCash, data.Exposure);
        foreach (var golferId in data.SponsoredGolferIds)
            brand.SignGolfer(golferId);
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

    private static string BuildDefaultPath()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(root, "GolfBrandSim", "save-slot-1.json");
    }
}
