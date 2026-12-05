using Aero.Flight.Application.Settings;

namespace Aero.Flight.Tests;

public sealed class SettingValidatorTests
{
    [Theory]
    [InlineData("#16a34a")]
    [InlineData("#fff")]
    [InlineData("green")]
    [InlineData("Error")]
    public void Color_accepts_hex_and_names(string value) =>
        Assert.Null(SettingValidator.ValidateValue("color", value));

    [Theory]
    [InlineData("red;evil")]
    [InlineData("#12")]
    [InlineData("#gggggg")]
    [InlineData("url(x)")]
    [InlineData("")]
    public void Color_rejects_anything_else(string value) =>
        Assert.NotNull(SettingValidator.ValidateValue("color", value));

    [Theory]
    [InlineData("bool", "true", true)]
    [InlineData("bool", "False", true)]
    [InlineData("bool", "yes", false)]
    [InlineData("int", "30", true)]
    [InlineData("int", "3.5", false)]
    [InlineData("int", "abc", false)]
    [InlineData("string", "anything at all", true)]
    [InlineData(null, "no type means free text", true)]
    public void Value_must_fit_its_type(string? type, string value, bool valid) =>
        Assert.Equal(valid, SettingValidator.ValidateValue(type, value) is null);

    [Fact]
    public void Value_over_the_length_limit_or_null_is_rejected()
    {
        Assert.NotNull(SettingValidator.ValidateValue("string", new string('x', SettingValidator.MaxValueLength + 1)));
        Assert.NotNull(SettingValidator.ValidateValue("string", null));
    }

    [Theory]
    [InlineData("Gantt.Resource.OpenColor", true)]
    [InlineData("a", true)]
    [InlineData("Resources.Counter-1_x", true)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData(".leading", false)]
    [InlineData("has space", false)]
    [InlineData("semi;colon", false)]
    public void Name_uses_letters_digits_and_separators(string name, bool valid) =>
        Assert.Equal(valid, SettingValidator.ValidateName(name) is null);

    [Fact]
    public void Name_over_the_length_limit_is_rejected() =>
        Assert.NotNull(SettingValidator.ValidateName(new string('a', SettingValidator.MaxNameLength + 1)));

    [Fact]
    public void Type_must_be_known_unless_the_row_already_has_it()
    {
        Assert.Null(SettingValidator.ValidateType("COLOR"));
        Assert.Null(SettingValidator.ValidateType(null));
        Assert.NotNull(SettingValidator.ValidateType("json"));
        Assert.Null(SettingValidator.ValidateType("json", "json"));
    }
}
