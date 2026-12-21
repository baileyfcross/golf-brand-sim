using System.Reflection;
using GolfBrandSim.Core.Design;
using Xunit;

namespace GolfBrandSim.Tests;

public sealed class RecordPrintingTests
{
    [Fact]
    public void V3_PrintsItsCoordinates()
    {
        Assert.Equal("(1, 0, -2.5)", new V3(1, 0, -2.5).ToString());
        Assert.Equal("(1, 0, 0)", new V3(0.5, 0, 0).Normalized.ToString());
    }

    [Fact]
    public void ATriangleCanBePrinted()
    {
        // This used to overflow the stack and kill the test run.
        var text = new MeshTriangle(new V3(1, 2, 3), new V3(0, 0, 1), new V3(-1, 0, 0), MeshPart.Face).ToString();

        Assert.Contains("(1, 2, 3)", text);
        Assert.Contains("Face", text);
    }

    /// <summary>
    /// A record's generated ToString prints its computed properties too. One that returns the record's own type
    /// (like V3.Normalized) prints forever unless the record writes its own ToString. Checked here by reflection, so
    /// a new one fails this test instead of crashing the whole run.
    /// </summary>
    [Fact]
    public void NoRecordPrintsItselfForever()
    {
        var generated = typeof(V3).Assembly.GetTypes()
            .Where(t => t.GetMethod("PrintMembers", BindingFlags.Instance | BindingFlags.NonPublic) is not null)
            .Where(t => t.GetMethod("ToString", Type.EmptyTypes)!.GetCustomAttribute<System.Runtime.CompilerServices.CompilerGeneratedAttribute>() is not null)
            .ToList();

        // The scan must see records with generated printing (MeshTriangle has one), or it is checking nothing.
        Assert.Contains(typeof(MeshTriangle), generated);
        Assert.DoesNotContain(typeof(V3), generated);

        var problems = generated
            .SelectMany(t => t.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(p => p.PropertyType == t)
                .Select(p => $"{t.Name}.{p.Name}"))
            .ToList();

        Assert.True(problems.Count == 0, "records that print themselves forever: " + string.Join(", ", problems));
    }
}
