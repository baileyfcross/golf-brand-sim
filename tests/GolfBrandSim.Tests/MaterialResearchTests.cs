using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Tests;

/// <summary>The researched materials: each is unlocked by a project, offered only where it fits, and does what it claims.</summary>
public sealed class MaterialResearchTests
{
    private static DesignReport Head(EquipmentType type, Action<HeadDesign> change)
    {
        var head = ReferenceDesigns.HeadFor(type);
        change(head);
        return DesignEvaluator.Evaluate(new ProductDesign(Guid.NewGuid(), "TEST", type, head, null, 1));
    }

    private static DesignReport Ball(Action<BallDesign> change)
    {
        var ball = ReferenceDesigns.Ball();
        change(ball);
        return DesignEvaluator.Evaluate(new ProductDesign(Guid.NewGuid(), "TEST", EquipmentType.Ball, null, ball, 1));
    }

    [Fact]
    public void EveryResearchedMaterial_HasAMaterialProject_AndEveryMaterialProjectUnlocksSomething()
    {
        foreach (var material in Materials.All.Where(m => m.RequiredTech is not null))
        {
            var node = TechTree.Find(material.RequiredTech!);
            Assert.NotNull(node);
            Assert.Equal(TechKind.Material, node!.Kind);
        }

        foreach (var node in TechTree.All.Where(n => n.Kind == TechKind.Material))
            Assert.Contains(Materials.All, m => m.RequiredTech == node.Id);
    }

    [Fact]
    public void Projects_AreSortedIntoCategoriesAndItems()
    {
        Assert.All(TechTree.All, n => Assert.All(n.Requires, r => Assert.NotNull(TechTree.Find(r))));
        Assert.All(TechTree.All.Where(n => n.Kind == TechKind.ProductLine), n => Assert.NotNull(n.ProductType));
        Assert.All(TechTree.All.Where(n => n.Kind != TechKind.Facility), n => Assert.False(n.IsGeneral));
        Assert.Contains(TechTree.All, n => n.Kind == TechKind.Facility && n.IsGeneral);
        foreach (var type in Enum.GetValues<EquipmentType>())
            Assert.Contains(TechTree.All, n => n.Kind == TechKind.Material && n.AppliesTo(type));
    }

    [Fact]
    public void Materials_AreOnlyOfferedForProductsTheySuit()
    {
        Assert.DoesNotContain(Materials.BerylliumCopper, Materials.ForRole(MaterialRole.Body, EquipmentType.Driver));
        Assert.Contains(Materials.BerylliumCopper, Materials.ForRole(MaterialRole.Body, EquipmentType.Putter));
        Assert.DoesNotContain(Materials.Magnesium, Materials.ForRole(MaterialRole.Body, EquipmentType.Irons));
        Assert.Contains(Materials.BoronSteel, Materials.ForRole(MaterialRole.Face, EquipmentType.Irons));
        Assert.Contains(Materials.Brass, Materials.ForRole(MaterialRole.Weight, EquipmentType.Driver));
    }

    [Fact]
    public void LighterDriverBodies_SaveHeadMass()
    {
        var titanium = Head(EquipmentType.Driver, _ => { });
        var ti811 = Head(EquipmentType.Driver, h => h.BodyMaterial = Materials.Ti811.Id);
        var forged = Head(EquipmentType.Driver, h => h.CrownMaterial = Materials.ForgedCarbon.Id);
        var woven = Head(EquipmentType.Driver, h => h.CrownMaterial = Materials.CarbonComposite.Id);

        Assert.True(ti811.Head!.Mass.MassG < titanium.Head!.Mass.MassG);
        Assert.True(forged.Head!.Mass.MassG < woven.Head!.Mass.MassG);
        Assert.True(forged.UnitCost > woven.UnitCost);
    }

    [Fact]
    public void StrongerFaces_SurviveWhereWeakerOnesCrack()
    {
        var titanium = Head(EquipmentType.Driver, h => h.FaceThicknessMm = 2.6);
        var sp700 = Head(EquipmentType.Driver, h => { h.FaceThicknessMm = 2.6; h.FaceMaterial = Materials.Sp700.Id; });
        Assert.True(sp700.DurabilitySafety > titanium.DurabilitySafety);

        var carbon = Head(EquipmentType.Irons, h => { h.BodyMaterial = Materials.CarbonSteel.Id; h.FaceMaterial = Materials.CarbonSteel.Id; });
        var boron = Head(EquipmentType.Irons, h => { h.BodyMaterial = Materials.BoronSteel.Id; h.FaceMaterial = Materials.BoronSteel.Id; });
        Assert.True(boron.DurabilitySafety > carbon.DurabilitySafety * 1.25);
        Assert.Equal(carbon.Values["Feel"], boron.Values["Feel"]);
    }

    [Fact]
    public void SofterSteels_FeelBetterInIrons_AndCopperInPutters()
    {
        var stainless = Head(EquipmentType.Irons, _ => { });
        var cast = Head(EquipmentType.Irons, h => h.BodyMaterial = Materials.CastSteel8620.Id);
        var chromoly = Head(EquipmentType.Irons, h => h.BodyMaterial = Materials.Chromoly.Id);
        Assert.True(cast.Values["Feel"] > stainless.Values["Feel"]);
        Assert.True(chromoly.Values["Feel"] > cast.Values["Feel"]);

        var steelPutter = Head(EquipmentType.Putter, _ => { });
        var copperPutter = Head(EquipmentType.Putter, h => h.BodyMaterial = Materials.BerylliumCopper.Id);
        Assert.True(copperPutter.Head!.Mass.MassG > steelPutter.Head!.Mass.MassG);
    }

    [Fact]
    public void NewBallMaterials_TradeSpeedSoftnessAndSpin()
    {
        var reference = Ball(_ => { });
        var hnp = Ball(b => b.CoreMaterial = Materials.HnpCore.Id);
        var graphene = Ball(b => b.CoreMaterial = Materials.GrapheneCore.Id);
        var tpu = Ball(b => b.CoverMaterial = Materials.TpuCover.Id);
        var urethane = Ball(b => b.CoverMaterial = Materials.UrethaneCover.Id);

        Assert.True(hnp.Values["Compression"] > graphene.Values["Compression"]);
        Assert.True(graphene.Values["Compression"] < reference.Values["Compression"]);
        Assert.True(tpu.UnitCost < urethane.UnitCost);
        Assert.True(tpu.UnitCost > reference.UnitCost);
    }
}
