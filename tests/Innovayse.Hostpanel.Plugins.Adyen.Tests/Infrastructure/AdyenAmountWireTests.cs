using System.Text.Json;
using Innovayse.Hostpanel.Plugins.Adyen.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.Adyen.Tests.Infrastructure;

/// <summary>
/// Reading Adyen's amount value exactly: no rounding, no scaling, no overflow.
/// </summary>
public sealed class AdyenAmountWireTests
{
    /// <summary>
    /// Reads a wire amount from the JSON text of its value.
    /// </summary>
    /// <param name="valueJson">The JSON text of the value.</param>
    /// <returns>The wire amount.</returns>
    private static AdyenAmountWire Read(string valueJson)
    {
        return JsonSerializer.Deserialize<AdyenAmountWire>($"{{\"currency\":\"EUR\",\"value\":{valueJson}}}")
            ?? throw new InvalidOperationException("The sample did not read.");
    }

    /// <summary>
    /// A whole number of minor units is read as it is, the zero decimal currencies included, and the largest long is
    /// still read.
    /// </summary>
    /// <param name="valueJson">The JSON text of the value.</param>
    /// <param name="expected">The expected minor units.</param>
    [Theory]
    [InlineData("1050", 1050L)]
    [InlineData("1", 1L)]
    [InlineData("9223372036854775807", long.MaxValue)]
    public void ToMinor_AWholeNumber_IsReadAsItIs(string valueJson, long expected)
    {
        Assert.Equal(expected, Read(valueJson).ToMinor());
    }

    /// <summary>
    /// A fraction, an exponent form, a number too large for a long, zero, a negative number, text, null and a missing
    /// value are never read, so nothing is rounded or cut.
    /// </summary>
    /// <param name="valueJson">The JSON text of the value.</param>
    [Theory]
    [InlineData("1050.5")]
    [InlineData("1050.0")]
    [InlineData("1.05e3")]
    [InlineData("9223372036854775808")]
    [InlineData("123456789012345678901234567890")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("\"1050\"")]
    [InlineData("null")]
    [InlineData("true")]
    public void ToMinor_AnythingButAPositiveWholeNumber_IsNotRead(string valueJson)
    {
        Assert.Null(Read(valueJson).ToMinor());
    }

    /// <summary>
    /// An amount with no value at all reads as unknown.
    /// </summary>
    [Fact]
    public void ToMinor_NoValue_IsNotRead()
    {
        var amount = JsonSerializer.Deserialize<AdyenAmountWire>("{\"currency\":\"EUR\"}");

        Assert.Null(amount?.ToMinor());
        Assert.Null(amount?.ValueText());
    }

    /// <summary>
    /// The value text is the number as Adyen wrote it, which the webhook signature is computed over.
    /// </summary>
    [Fact]
    public void ValueText_ANumber_IsTheTextAdyenWrote()
    {
        Assert.Equal("1050", Read("1050").ValueText());
        Assert.Null(Read("\"1050\"").ValueText());
    }
}
