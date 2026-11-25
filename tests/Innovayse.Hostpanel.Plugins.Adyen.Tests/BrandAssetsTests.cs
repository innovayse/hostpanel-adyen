using System.Xml.Linq;
using Innovayse.Hostpanel.Plugins.Adyen.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests;

/// <summary>
/// The plugin icon is Adyen's official square app icon and the logo in the design sources is the official wordmark,
/// each with its path data untouched. The wordmark data below is the path of Adyen's press kit file "Adyen logo on
/// white background" (https://www.adyen.com/press-and-media/presskit), written here in pieces only so that no line is
/// too long.
/// </summary>
public sealed class BrandAssetsTests
{
    /// <summary>
    /// The fill of the logo in the press kit file.
    /// </summary>
    private const string LogoFill = "#00D16A";

    /// <summary>
    /// The path data of the official app icon, character for character: the square mark with its rounded corner.
    /// </summary>
    private const string OfficialIconPath = "M0 0H426.667C473.813 0 512 38.1867 512 85.3333V512H85.3333"
        + "C38.1867 512 0 473.813 0 426.667V213.333H213.333V384H298.667V128H0V0Z";

    /// <summary>
    /// The names of the design sources, which place the logo.
    /// </summary>
    private static readonly string[] DesignSources =
    [
        "adyen-cover.svg",
        "adyen-1-hero.svg",
        "adyen-2-settings.svg",
        "adyen-3-checkout.svg",
    ];

    /// <summary>
    /// The path data of the official logo, character for character.
    /// </summary>
    private static readonly string OfficialLogoPath = string.Concat(
        "M76 76.138h31.724a6.343 6.343 0 0 1 6.345 6.345v31.724H82.345",
        "A6.343 6.343 0 0 1 76 107.862V92h15.862v12.69h6.345V85.655H76z",
        "M253.655 76.138v38.069h15.862V85.655h6.345v28.552h15.862V82.483a6.343 6.343 0 0 0-6.345-6.345z",
        "M164.828 130.069h31.724a6.343 6.343 0 0 0 6.345-6.345V76.138h-15.863v28.552h-6.344V76.138",
        "h-15.862v31.724a6.343 6.343 0 0 0 6.344 6.345h15.862v6.345h-22.206z",
        "M247.31 114.207h-31.724a6.343 6.343 0 0 1-6.345-6.345V76.138h31.725a6.343 6.343 0 0 1 6.344 6.345",
        "v15.862h-15.862v-12.69h-6.345v19.035h22.207z",
        "M158.483 60.276v53.931h-31.724a6.343 6.343 0 0 1-6.345-6.345v-25.38",
        "a6.343 6.343 0 0 1 6.345-6.344h9.517v28.552h6.345V60.276z");

    /// <summary>
    /// Reads the path data of every path with a given fill in an SVG file.
    /// </summary>
    /// <param name="path">The path of the SVG file.</param>
    /// <param name="fill">The fill to look for.</param>
    /// <returns>The path data, one string per path.</returns>
    private static List<string> PathsFilled(string path, string fill)
    {
        // XDocument.Load refuses a DTD by default, so the file cannot pull in anything external.
        return XDocument.Load(path).Descendants()
            .Where(element => element.Name.LocalName == "path" && element.Attribute("fill")?.Value == fill)
            .Select(element => element.Attribute("d")?.Value ?? string.Empty)
            .ToList();
    }

    /// <summary>
    /// The icon is the official square app icon (512 by 512, one path) with only <c>role="img"</c> and a title added:
    /// the same root attributes, the same path data, no wide wordmark.
    /// </summary>
    [Fact]
    public void Icon_TheFile_IsTheOfficialSquareAppIconWithOnlyARoleAndATitleAdded()
    {
        var iconPath = RepositoryFiles.ProjectPath("assets", "icon.svg");
        var root = XDocument.Load(iconPath).Root
            ?? throw new InvalidOperationException("The icon has no root.");

        Assert.Equal(
            new[]
            {
                "fill=none", "height=512", "role=img", "viewBox=0 0 512 512", "width=512",
                "xmlns=http://www.w3.org/2000/svg",
            },
            root.Attributes().Select(attribute => $"{attribute.Name.LocalName}={attribute.Value}").Order().ToArray());
        Assert.Equal(new[] { "title", "path" }, root.Elements().Select(e => e.Name.LocalName).ToArray());
        Assert.Equal(OfficialIconPath, Assert.Single(PathsFilled(iconPath, LogoFill)));
    }

    /// <summary>
    /// Every design source places the same path data unchanged: one logo path, no redrawn copy.
    /// </summary>
    [Fact]
    public void DesignSources_TheLogo_IsTheOfficialPathDataUnchanged()
    {
        foreach (var name in DesignSources)
        {
            var paths = PathsFilled(RepositoryFiles.Path("design", name), LogoFill);

            Assert.Equal(OfficialLogoPath, Assert.Single(paths));
        }
    }
}
