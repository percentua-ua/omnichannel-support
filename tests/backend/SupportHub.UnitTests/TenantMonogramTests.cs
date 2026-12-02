using System.Xml.Linq;
using SupportHub.DataLayer.Tenancy;

namespace SupportHub.UnitTests;

public sealed class TenantMonogramTests
{
    private static string Fill(string svg) => XElement.Parse(svg).Elements().First().Attribute("fill")!.Value;

    [Fact]
    [Trait("Req", "TEN-026")]
    public void The_monogram_shows_the_initials_with_a_colour_from_the_id_only()
    {
        var stepUp = TenantCatalog.Monogram("shoes", "Step Up");

        Assert.Equal(stepUp, TenantCatalog.Monogram("shoes", "Step Up"));
        Assert.Equal("SU", XElement.Parse(stepUp).Elements().Last().Value);
        Assert.Equal("S", XElement.Parse(TenantCatalog.Monogram("shoes", "Shoes")).Elements().Last().Value);
        Assert.Equal(Fill(stepUp), Fill(TenantCatalog.Monogram("shoes", "Shoes")));
        Assert.NotEqual(Fill(stepUp), Fill(TenantCatalog.Monogram("boots", "Step Up")));
        Assert.Equal("<&", XElement.Parse(TenantCatalog.Monogram("odd", "<odd &name")).Elements().Last().Value);
    }
}
