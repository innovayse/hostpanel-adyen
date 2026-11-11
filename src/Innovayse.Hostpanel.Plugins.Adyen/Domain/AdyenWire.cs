namespace Innovayse.Hostpanel.Plugins.Adyen.Domain;

/// <summary>Converts between Adyen's status words and this plugin's enums.</summary>
internal static class AdyenWire
{
    /// <summary>
    /// Reads a status word such as <c>completed</c> or <c>AUTHORISATION</c> into the enum member of the same name, in any case.
    /// A word that is empty, holds anything but letters (so never a number or a comma separated list, which the enum parser
    /// would add together into another member) or is not a member answers <paramref name="unknown"/>, so a status Adyen
    /// adds later never throws and never counts as success.
    /// </summary>
    /// <typeparam name="TEnum">The status enum.</typeparam>
    /// <param name="raw">The status word as Adyen sent it; may be <see langword="null"/>.</param>
    /// <param name="unknown">The member to answer for a word that is not understood.</param>
    /// <returns>The member that names the word, or <paramref name="unknown"/>.</returns>
    public static TEnum Parse<TEnum>(string? raw, TEnum unknown)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrEmpty(raw) || !raw.All(char.IsAsciiLetter))
        {
            return unknown;
        }

        return Enum.TryParse(raw, true, out TEnum value) && Enum.IsDefined(value) ? value : unknown;
    }

    /// <summary>Writes an enum member as the camel case word Adyen's JSON uses, for example <c>PaymentPending</c> as <c>paymentPending</c>.</summary>
    /// <typeparam name="TEnum">The status enum.</typeparam>
    /// <param name="value">The member.</param>
    /// <returns>The word.</returns>
    public static string Word<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
