using System;
using System.IO;
using System.Linq;
using NetTopologySuite.Geometries;
using VL.NetTopologySuite;
using Xunit;

namespace VL.NetTopologySuite.Tests;

/// <summary>
/// The data of the help patch 'Example Countries and cities under the mouse' (Natural Earth, public
/// domain), read as the patch reads it: one WKT per file, one name per line, the names lined up with
/// the geometries by position. A file regenerated out of step would put the wrong name on a city.
/// </summary>
public class WorldHelpDataTests
{
    internal static string AssetsFolder() => Assets();

    static string Assets()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "VL.NetTopologySuite.nuspec")))
            dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return Path.Combine(dir!, "help", "VL.NetTopologySuite", "Assets");
    }

    static (Geometry[] Geometries, string[] Names) Load(string name)
    {
        var geometry = IONodes.FromWKT(File.ReadAllText(Path.Combine(Assets(), name + ".wkt")), null, out var ok, out var error);
        Assert.True(ok, error);
        var names = File.ReadAllText(Path.Combine(Assets(), name + ".txt")).Split("\r\n");
        return (GeometryNodes.Geometries(geometry).ToArray(), names);
    }

    [Fact]
    public void Every_city_and_country_has_its_name_and_the_names_split_on_CRLF()
    {
        var cities = Load("cities");
        var countries = Load("countries");
        Assert.Equal(7342, cities.Geometries.Length);
        Assert.Equal(cities.Geometries.Length, cities.Names.Length);
        Assert.Equal(177, countries.Geometries.Length);
        Assert.Equal(countries.Geometries.Length, countries.Names.Length);
        Assert.DoesNotContain(cities.Names.Concat(countries.Names), n => n.Length == 0 || n.Contains('\n'));
    }

    [Theory]
    [InlineData(139.69, 35.69, "Japan", "Tokyo, Japan")]
    [InlineData(2.35, 48.86, "France", "Paris, France")]
    [InlineData(-74.0, 40.71, "United States of America", "New York, United States of America")]
    public void A_place_finds_its_country_and_its_nearest_city(double lon, double lat, string country, string city)
    {
        var countries = Load("countries");
        var cities = Load("cities");
        var here = GeometryNodes.Point(GeometryNodes.Coordinate(lon, lat));

        var countryIndex = new SpatialIndexNode().Update(countries.Geometries, out _, out _);
        IndexNodes.Query(countryIndex, here, SpatialPredicate.Intersects, out var inCountry, out _);
        Assert.Equal(country, countries.Names[inCountry.Single()]);

        var cityIndex = new SpatialIndexNode().Update(cities.Geometries, out _, out _);
        IndexNodes.Nearest(cityIndex, here, 1, 0, out var nearest, out _);
        Assert.Equal(city, cities.Names[nearest.Single()]);
    }

    [Fact]
    public void Every_country_is_valid()
    {
        var countries = Load("countries");
        var invalid = countries.Geometries.Select((g, i) => (g, i)).Where(x => !x.g.IsValid).Select(x => countries.Names[x.i] + ": " + new global::NetTopologySuite.Operation.Valid.IsValidOp(x.g).ValidationError);
        Assert.Empty(invalid);
    }
}
