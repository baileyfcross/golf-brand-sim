using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Finance;
using GolfBrandSim.Core.Simulation;

namespace GolfBrandSim.Core.Domain;

public sealed class Brand
{
    public Brand(
        Guid id,
        string name,
        ProductCategory specialization,
        decimal cashBalance,
        IEnumerable<BrandProduct> products,
        IEnumerable<ResearchState> researchTracks,
        IEnumerable<SponsorshipContract> contracts)
    {
        Id = id;
        Name = name;
        Specialization = specialization;
        CashBalance = cashBalance;
        Products = products.ToList();
        ResearchTracks = researchTracks.ToList();
        Contracts = contracts.ToList();
    }

    public Guid Id { get; }

    public string Name { get; }

    public ProductCategory Specialization { get; }

    public decimal CashBalance { get; private set; }

    /// <summary>Bank loans still being paid back.</summary>
    public IList<Loan> Loans { get; } = new List<Loan>();

    /// <summary>How many weeks in a row have ended with cash below zero.</summary>
    public int WeeksOverdrawn { get; private set; }

    /// <summary>Counts a finished week toward bankruptcy, or clears the count if cash is back at zero or above.</summary>
    public void CountOverdrawnWeek() => WeeksOverdrawn = CashBalance < 0m ? WeeksOverdrawn + 1 : 0;

    /// <summary>Restores the count from a save.</summary>
    public void RestoreWeeksOverdrawn(int weeks) => WeeksOverdrawn = Math.Max(0, weeks);

    public IList<BrandProduct> Products { get; }

    public IList<ResearchState> ResearchTracks { get; }

    public IList<SponsorshipContract> Contracts { get; }

    /// <summary>Fame earned from sponsored golfers' results, counted in brand value. It builds up over the seasons.</summary>
    public decimal Exposure { get; private set; }

    public void AddExposure(decimal amount) => Exposure += amount;

    /// <summary>This season's wins (majors included) by golfers while they were signed to the brand.</summary>
    public int SeasonWins { get; private set; }

    public int SeasonMajors { get; private set; }

    public int SeasonTopTens { get; private set; }

    public void AddResults(int wins, int majors, int topTens)
    {
        SeasonWins += wins;
        SeasonMajors += majors;
        SeasonTopTens += topTens;
    }

    /// <summary>Clears the season's results and moves running deals back by one season; finished deals are dropped.</summary>
    public void StartNextSeason(IReadOnlySet<Guid> retired)
    {
        SeasonWins = SeasonMajors = SeasonTopTens = 0;
        var running = Contracts
            .Where(c => c.EndWeek > SeasonCalendar.WeeksPerSeason && !retired.Contains(c.GolferId))
            .Select(c => new SponsorshipContract(c.GolferId, c.ContractName, c.WinningsShareRate, c.AnnualRetainer,
                c.StartWeek - SeasonCalendar.WeeksPerSeason, c.EndWeek - SeasonCalendar.WeeksPerSeason))
            .ToList();
        Contracts.Clear();
        foreach (var contract in running)
            Contracts.Add(contract);
    }

    /// <summary>Equipment research: finished projects and projects under way.</summary>
    public ResearchLab Lab { get; } = new();

    /// <summary>Product designs made in the lab.</summary>
    public IList<ProductDesign> Designs { get; } = new List<ProductDesign>();

    /// <summary>Excitement from sponsored golfers' recent results; lifts sales of every product.</summary>
    public double Buzz { get; private set; }

    public void SetBuzz(double buzz) => Buzz = Math.Max(0, buzz);

    public bool EquipmentUnlocked => GetResearch(ProductCategory.Equipment).IsUnlocked;

    /// <summary>Unopened skin packs.</summary>
    public int Packs { get; private set; }

    /// <summary>Skins in the collection (stock skins are always owned and not listed).</summary>
    public ISet<string> OwnedSkins { get; } = new HashSet<string>();

    public void AddPacks(int count) => Packs = Math.Max(0, Packs + count);

    public bool UsePack()
    {
        if (Packs <= 0) return false;
        Packs--;
        return true;
    }

    /// <summary>Adds a skin to the collection. False if it was already owned.</summary>
    public bool AddSkin(string skinId) => OwnedSkins.Add(skinId);

    public bool OwnsSkin(Skin skin) => skin.IsStock || OwnedSkins.Contains(skin.Id);

    /// <summary>Puts an owned skin on a design and on any product made from it. Returns false if not owned.</summary>
    public bool ApplySkin(ProductDesign design, Skin skin)
    {
        if (skin.Type != design.Type || !OwnsSkin(skin))
            return false;

        design.SkinId = skin.Id;
        foreach (var product in Products.Where(p => p.Equipment?.DesignId == design.Id))
            product.Equipment!.SkinId = skin.Id;
        return true;
    }

    /// <summary>Fan points earned by the brand's golfers' results; they buy skin packs.</summary>
    public int FanPoints { get; private set; }

    public void AddFanPoints(int points) => FanPoints = Math.Max(0, FanPoints + points);

    /// <summary>Trades fan points for a pack. False if there aren't enough points.</summary>
    public bool BuyPack()
    {
        if (FanPoints < SkinCatalog.PackPointCost) return false;
        FanPoints -= SkinCatalog.PackPointCost;
        Packs++;
        return true;
    }

    /// <summary>Starts a research project. Returns why it couldn't start, or null.</summary>
    public string? StartResearch(string techId)
    {
        if (!EquipmentUnlocked)
            return "UNLOCK EQUIPMENT FIRST";

        var reason = Lab.WhyNot(techId, CashBalance);
        if (reason is not null)
            return reason;

        CashBalance -= TechTree.Get(techId).Cost;
        Lab.Start(techId);
        return null;
    }

    /// <summary>Whether a product type has been researched (and equipment unlocked).</summary>
    public bool CanDesign(EquipmentType type) => EquipmentUnlocked && Lab.Has(TechTree.ForProductType(type));

    /// <summary>
    /// Gives an equipment brand its first driver: the driver-design research, a tour-standard design, and that design
    /// on sale at the reference price (no tooling cost).
    /// </summary>
    public void AddEquipmentStarter(int week)
    {
        if (Lab.Has(TechTree.DriverDesign))
            return;

        Lab.Completed.Add(TechTree.DriverDesign);
        var design = ReferenceDesigns.For(EquipmentType.Driver, $"{Name} TOUR DRIVER", week);
        Designs.Add(design);
        var report = DesignEvaluator.Evaluate(design);
        LaunchEquipment(design, report, DesignRatings.Rate(report), ProductDemandService.ReferencePrice(EquipmentType.Driver), week, free: true);
    }

    /// <summary>
    /// Puts a tested design on sale. Pays the tooling cost unless <paramref name="free"/>. Returns why it couldn't
    /// launch, or null.
    /// </summary>
    public string? LaunchEquipment(ProductDesign design, DesignReport report, DesignRating rating, decimal price, int week, bool free = false)
    {
        if (!CanDesign(design.Type))
            return "RESEARCH THIS PRODUCT TYPE FIRST";
        if (report.FaceCracks)
            return "THE FACE CRACKS IN TESTING";
        if (price <= report.UnitCost / ProductDemandService.WholesaleShare)
            return "PRICE IS BELOW COST";

        var tooling = free ? 0m : ProductDemandService.ToolingCost(design.Type);
        if (CashBalance < tooling)
            return "NOT ENOUGH CASH FOR TOOLING";

        CashBalance -= tooling;
        Products.Add(new BrandProduct(design.Name, ProductCategory.Equipment, 0m, 0m, true, ProductQualityTier.Standard)
        {
            Equipment = new EquipmentLine(design.Id, design.Type, price, report.UnitCost, rating.SalesScore, rating.Skills,
                report.Conforming, report.DurabilitySafety, week, tooling)
            {
                SkinId = design.SkinId
            }
        });

        // Every paid launch earns a skin pack.
        if (!free)
            Packs++;
        return null;
    }

    /// <summary>Restores exposure from a save.</summary>
    public void RestoreExposure(decimal exposure) => Exposure = exposure;

    public void ApplyCashChange(decimal amount)
    {
        CashBalance += amount;
    }

    public ResearchState GetResearch(ProductCategory category)
    {
        return ResearchTracks.Single(track => track.Category == category);
    }

    public bool HasProductInCategory(ProductCategory category)
    {
        return Products.Any(product => product.Category == category && product.IsActive);
    }

    /// <summary>Signs a golfer to a contract using the given template. Returns false if already contracted or insufficient cash.</summary>
    public bool SignGolfer(Guid golferId, ContractTemplate template, int currentWeek)
    {
        if (Contracts.Any(c => c.GolferId == golferId && c.IsActiveForWeek(currentWeek)))
            return false;

        if (CashBalance < template.SigningBonus)
            return false;

        CashBalance -= template.SigningBonus;

        var endWeek = currentWeek + template.DurationWeeks - 1;
        Contracts.Add(new SponsorshipContract(
            golferId,
            template.Name,
            template.WinningsShareRate,
            template.AnnualRetainer,
            currentWeek,
            endWeek));

        return true;
    }

    /// <summary>
    /// Launches a new product. Deducts launch cost from cash. Returns false if category not unlocked or insufficient cash.
    /// </summary>
    public bool LaunchProduct(string productName, ProductCategory category, ProductQualityTier tier)
    {
        // Equipment is designed and launched through the lab (see LaunchEquipment).
        if (category == ProductCategory.Equipment) return false;
        if (!GetResearch(category).IsUnlocked) return false;

        var launchCost = BrandProduct.GetLaunchCost(tier);
        if (CashBalance < launchCost) return false;

        CashBalance -= launchCost;
        Products.Add(BrandProduct.CreateByTier(productName, category, tier));
        return true;
    }

    /// <summary>
    /// Invests cash in research for a category. $5,000 per point. Cash is only charged when the
    /// result is <see cref="ResearchInvestmentResult.Invested"/> or <see cref="ResearchInvestmentResult.Unlocked"/>.
    /// </summary>
    public ResearchInvestmentResult InvestInResearch(ProductCategory category, decimal cashAmount)
    {
        if (cashAmount <= 0) return ResearchInvestmentResult.InvalidAmount;

        var track = GetResearch(category);
        if (track.IsUnlocked) return ResearchInvestmentResult.AlreadyUnlocked;

        if (CashBalance < cashAmount) return ResearchInvestmentResult.InsufficientCash;

        CashBalance -= cashAmount;
        var points = Math.Max(1, (int)(cashAmount / 5000m));
        var justUnlocked = track.Advance(points);

        if (justUnlocked && category == ProductCategory.Equipment)
        {
            AddEquipmentStarter(1);
        }
        else if (justUnlocked && !HasProductInCategory(category))
        {
            Products.Add(BrandProduct.CreateExpansionLine(Name, category));
        }

        return justUnlocked ? ResearchInvestmentResult.Unlocked : ResearchInvestmentResult.Invested;
    }

    /// <summary>
    /// Re-signs one of the brand's golfers on new terms (a renewal or a matched rival bid): the current
    /// contract is replaced from this week on and the new signing bonus is paid. Returns false if cash is short.
    /// </summary>
    public bool ResignGolferFromOffer(ContractOffer offer, int currentWeek)
    {
        if (CashBalance < offer.SigningBonus)
            return false;

        ReleaseGolfer(offer.GolferId, currentWeek);
        return SignGolferFromOffer(offer, currentWeek);
    }

    /// <summary>Ends the golfer's active contract, if any. Returns true if there was one.</summary>
    public bool ReleaseGolfer(Guid golferId, int currentWeek)
    {
        var active = Contracts.FirstOrDefault(c => c.GolferId == golferId && c.IsActiveForWeek(currentWeek));
        return active is not null && Contracts.Remove(active);
    }

    /// <summary>
    /// Signs a golfer using a custom negotiated offer. Deducts signing bonus from cash.
    /// Returns false if already contracted or insufficient cash.
    /// </summary>
    public bool SignGolferFromOffer(ContractOffer offer, int currentWeek)
    {
        if (Contracts.Any(c => c.GolferId == offer.GolferId && c.IsActiveForWeek(currentWeek)))
            return false;

        if (CashBalance < offer.SigningBonus)
            return false;

        CashBalance -= offer.SigningBonus;

        var annualRetainer = offer.WeeklyRetainer * 52m;
        var endWeek = currentWeek + offer.DurationWeeks - 1;

        Contracts.Add(new SponsorshipContract(
            offer.GolferId,
            "CUSTOM DEAL",
            offer.WinningsShareRate,
            annualRetainer,
            currentWeek,
            endWeek));

        return true;
    }
}
