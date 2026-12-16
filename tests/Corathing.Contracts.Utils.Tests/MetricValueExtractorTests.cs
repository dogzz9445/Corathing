using Corathing.Contracts.Live;
using Corathing.Widgets.Basics.DataSources.Metrics;

namespace Corathing.Contracts.Utils.Tests;

public class MetricValueExtractorTests
{
    private static readonly DateTimeOffset Time = DateTimeOffset.Now;

    [Theory]
    [InlineData("42\n", 42.0)]
    [InlineData("  -1.5 ", -1.5)]
    [InlineData("\"7\"", 7.0)]
    public void Whole_output_is_parsed_as_number(string output, double expected)
    {
        Assert.Equal(expected, MetricValueExtractor.Extract(output, null, Time).Number);
    }

    [Fact]
    public void Whole_output_falls_back_to_text_and_boolean()
    {
        Assert.Equal("running", MetricValueExtractor.Extract("running\r\n", "", Time).Text);
        Assert.True(MetricValueExtractor.Extract("true", null, Time).Boolean);
    }

    [Theory]
    [InlineData("data.items[1].value", 20.0)]
    [InlineData("$.data.items[0].value", 10.0)]
    [InlineData("data.count", 2.0)]
    [InlineData("data.ratio", 0.25)]
    [InlineData("data.text", 99.0)]
    public void Path_reads_numbers_from_json(string path, double expected)
    {
        Assert.Equal(expected, MetricValueExtractor.Extract(Json, path, Time).Number);
    }

    [Fact]
    public void Path_reads_other_kinds()
    {
        Assert.True(MetricValueExtractor.Extract(Json, "data.healthy", Time).Boolean);
        Assert.Equal("eu-1", MetricValueExtractor.Extract(Json, "data.region", Time).Text);
        Assert.Equal("""{"value":10}""", MetricValueExtractor.Extract(Json, "data.items[0]", Time).Text);
        Assert.Equal(1.0, MetricValueExtractor.Extract("[1,2,3]", "[0]", Time).Number);
    }

    [Theory]
    [InlineData("data.missing", "not found")]
    [InlineData("data.items[5]", "not found")]
    [InlineData("data.count.deeper", "not found")]
    [InlineData("data.nothing", "null")]
    [InlineData("data.items[x]", "invalid path")]
    public void Path_problems_become_failed_values(string path, string message)
    {
        var value = MetricValueExtractor.Extract(Json, path, Time);
        Assert.False(value.IsGood);
        Assert.Contains(message, value.Error);
    }

    [Fact]
    public void Path_on_non_json_output_fails()
    {
        var value = MetricValueExtractor.Extract("hello", "a.b", Time);
        Assert.Contains("not JSON", value.Error);
    }

    private const string Json = """
        {
          "data": {
            "count": 2,
            "ratio": 0.25,
            "text": "99",
            "healthy": true,
            "region": "eu-1",
            "nothing": null,
            "items": [ { "value": 10 }, { "value": 20 } ]
          }
        }
        """;
}
