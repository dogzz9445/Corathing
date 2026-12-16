using System.Text.Json.Nodes;

using Corathing.Contracts.Live;
using Corathing.Widgets.Basics.DataSources.Variables;

namespace Corathing.Contracts.Utils.Tests;

public class VariableValuesTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    [Fact]
    public void Valid_drops_bad_and_duplicate_ids_with_reasons()
    {
        var problems = new List<string>();
        var valid = VariableValues.Valid(
        [
            new() { Id = "lights" },
            new() { Id = "room.temp", Kind = LiveValueKind.Number },
            new() { Id = "" },
            new() { Id = "1st" },
            new() { Id = "has space" },
            new() { Id = "lights" },
        ], problems);

        Assert.Equal(["lights", "room.temp"], valid.Select(v => v.Id));
        Assert.Equal(4, problems.Count);
        Assert.Contains(problems, p => p.Contains("used twice"));
    }

    [Fact]
    public void Points_are_writable_and_named_by_id_when_name_is_empty()
    {
        var point = VariableValues.ToPoint(new VariableDefinition { Id = "fan", Kind = LiveValueKind.Boolean });
        Assert.True(point.Writable);
        Assert.Equal("fan", point.Name);
        Assert.Equal(LiveValueKind.Boolean, point.Kind);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData(" ON ", true)]
    [InlineData("1", true)]
    [InlineData("yes", true)]
    [InlineData("false", false)]
    [InlineData("off", false)]
    [InlineData("0", false)]
    public void Boolean_accepts_common_words(string text, bool expected)
    {
        Assert.True(VariableValues.TryParse(new VariableDefinition { Id = "a" }, text, out var value, out _));
        Assert.Equal(expected, value!.GetValue<bool>());
    }

    [Fact]
    public void Boolean_rejects_other_text()
    {
        Assert.False(VariableValues.TryParse(new VariableDefinition { Id = "a" }, "maybe", out _, out var error));
        Assert.Contains("true/false", error);
    }

    [Theory]
    [InlineData("21.5", true)]
    [InlineData("-3", false)]
    [InlineData("101", false)]
    [InlineData("1,5", false)]
    [InlineData("NaN", false)]
    public void Number_uses_invariant_culture_and_range(string text, bool ok)
    {
        var definition = new VariableDefinition { Id = "t", Kind = LiveValueKind.Number, Minimum = 0, Maximum = 100 };
        Assert.Equal(ok, VariableValues.TryParse(definition, text, out var value, out var error));
        if (ok)
            Assert.Equal(21.5, value!.GetValue<double>());
        else
            Assert.NotNull(error);
    }

    [Fact]
    public void Text_keeps_input_and_unwraps_json_strings()
    {
        var definition = new VariableDefinition { Id = "s", Kind = LiveValueKind.Text };
        VariableValues.TryParse(definition, "  hi  ", out var plain, out _);
        VariableValues.TryParse(definition, "\"a \\\"b\\\"\"", out var quoted, out _);
        Assert.Equal("  hi  ", plain!.GetValue<string>());
        Assert.Equal("a \"b\"", quoted!.GetValue<string>());
    }

    [Fact]
    public void Live_values_default_by_kind_and_accept_values_stored_as_text()
    {
        Assert.Equal(false, VariableValues.ToLiveValue(new VariableDefinition { Id = "a" }, Now).Boolean);
        Assert.Equal(0, VariableValues.ToLiveValue(new VariableDefinition { Id = "n", Kind = LiveValueKind.Number }, Now).Number);
        Assert.Equal("", VariableValues.ToLiveValue(new VariableDefinition { Id = "s", Kind = LiveValueKind.Text }, Now).Text);

        var storedAsText = new VariableDefinition { Id = "a", Value = JsonValue.Create("on") };
        Assert.Equal(true, VariableValues.ToLiveValue(storedAsText, Now).Boolean);

        var number = new VariableDefinition { Id = "n", Kind = LiveValueKind.Number, Value = JsonNode.Parse("2.5") };
        Assert.Equal(2.5, VariableValues.ToLiveValue(number, Now).Number);
    }

    [Fact]
    public void Live_value_fails_when_stored_value_does_not_fit_the_kind()
    {
        var wrong = new VariableDefinition { Id = "n", Kind = LiveValueKind.Number, Maximum = 10, Value = JsonNode.Parse("50") };
        var value = VariableValues.ToLiveValue(wrong, Now);
        Assert.False(value.IsGood);
        Assert.NotNull(value.Error);
    }
}
