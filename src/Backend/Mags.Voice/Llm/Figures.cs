using System.Globalization;
using Mags.Text;

namespace Mags.Voice.Llm;

/// <summary>
/// The figures a query returns, rounded and written as they are to be spoken (docs/voice-llm-views.md "The Ledger's
/// Views", docs/crew-member-query.md), so that the LLM rounds nothing: an amount of aUEC to three significant figures (12,437 is
/// 12,400, and 845 stays 845), hours to one decimal place, a share of the tank to a whole percent, a distance in
/// kilometres to two significant figures, SCU to at most two decimal places, a shield's points and a quantum drive's
/// speed to three significant figures, as aUEC are, and seconds, minutes and a ratio to one decimal place. Hours and shares are written by
/// <see cref="Decimals.Fixed"/>, as the console report writes them, so that a figure spoken and printed agree.
/// </summary>
public static class Figures
{
    /// <summary>An amount of aUEC, or a rate in aUEC per hour, to three significant figures, with thousands' commas.</summary>
    public static string Aeuc(double amount) => ThreeFigures(amount);

    /// <summary>A shield's points, or points a second, or a cooler's units of coolant, to three significant figures, with thousands' commas: <c>42,200</c>.</summary>
    public static string Points(double points) => ThreeFigures(points);

    /// <summary>A quantum drive's speed in km/s, to three significant figures, with thousands' commas: <c>238,000</c>.</summary>
    public static string KilometresPerSecond(double speed) => ThreeFigures(speed);

    /// <summary>Seconds to one decimal place: <c>6.9</c>.</summary>
    public static string Seconds(double seconds) => Decimals.Fixed(seconds, 1);

    /// <summary>Minutes to one decimal place: <c>8.0</c>.</summary>
    public static string Minutes(double minutes) => Decimals.Fixed(minutes, 1);

    /// <summary>A ratio to one decimal place: <c>2.1</c>, so that "about twice" has its 2.0 in the result.</summary>
    public static string Times(double ratio) => Decimals.Fixed(ratio, 1);

    /// <summary>A figure to three significant figures, with thousands' commas, a figure under 100 rounded to a whole number.</summary>
    private static string ThreeFigures(double amount)
    {
        if (amount == 0)
        {
            return "0";
        }

        var magnitude = (int)Math.Floor(Math.Log10(Math.Abs(amount)));
        var scale = Math.Pow(10, magnitude - 2);
        var rounded = scale >= 1 ? Math.Round(amount / scale, MidpointRounding.AwayFromZero) * scale : Math.Round(amount, MidpointRounding.AwayFromZero);
        return ((long)rounded).ToString("#,0", CultureInfo.InvariantCulture);
    }

    /// <summary>Hours to one decimal place: <c>0.6</c>.</summary>
    public static string Hours(double hours) => Decimals.Fixed(hours, 1);

    /// <summary>
    /// A share, given as a fraction, to a whole percent: <c>12%</c>, and <c>-12%</c> below 0, though no fuel figure
    /// reaches the LLM below 0 (docs/voice-llm-readings.md "A Reading Whose Sign Matters"). A share that rounds to 0 is
    /// <c>0%</c>, never <c>-0%</c>.
    /// </summary>
    public static string Share(double fraction) => Decimals.Fixed(fraction * 100, 0) + "%";

    /// <summary>
    /// A time in minutes as it is to be spoken: "under a minute", whole minutes up to 90 (<c>1 minute</c>,
    /// <c>12 minutes</c>), else hours to one decimal place (<c>2.5 hours</c>).
    /// </summary>
    public static string Duration(double minutes)
    {
        if (minutes < 1)
        {
            return "under a minute";
        }

        var whole = (long)Math.Round(minutes, MidpointRounding.AwayFromZero);
        return whole switch
        {
            1 => "1 minute",
            <= 90 => string.Create(CultureInfo.InvariantCulture, $"{whole} minutes"),
            _ => Hours(minutes / 60) + " hours",
        };
    }

    /// <summary>
    /// A distance in metres as kilometres to two significant figures, with thousands' commas, and millions of
    /// kilometres in words: <c>780 km</c>, <c>1,200 km</c>, <c>1.2 million km</c> (docs/locations.md "Distances").
    /// </summary>
    public static string Kilometres(double metres)
    {
        var kilometres = Math.Abs(metres) / 1000;
        if (kilometres == 0)
        {
            return "0 km";
        }

        var rounded = TwoFigures(kilometres);
        return rounded >= 1_000_000
            ? Digits(TwoFigures(rounded / 1_000_000)) + " million km"
            : Digits(rounded) + " km";
    }

    /// <summary>
    /// A temperature in °C, to <paramref name="decimals"/> places, as the player reads it:
    /// <c>36.6 degrees</c>, <c>-12 degrees</c>.
    /// </summary>
    public static string Degrees(double celsius, int decimals) => Decimals.Fixed(celsius, decimals) + " degrees";

    /// <summary>A heart rate in whole beats a minute: <c>72 beats a minute</c>.</summary>
    public static string BeatsPerMinute(double rate) => Decimals.Fixed(rate, 0) + " beats a minute";

    /// <summary>A whole count, as digits: <c>4</c>.</summary>
    public static string Count(long count) => count.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// SCU to at most two decimal places, without trailing zeros: <c>180</c>, <c>15.6</c>, <c>0.04</c>. An amount that
    /// rounds to 0 is <c>0</c>, never <c>-0</c>.
    /// </summary>
    public static string Scu(double scu)
    {
        // Rounded as the decimal it reads as, its shortest form, so that 1.005 is 1.01; a figure past what a decimal holds
        // is no SCU, and is rounded as a double.
        if (double.IsFinite(scu) && Math.Abs(scu) < 1e15)
        {
            var shortest = decimal.Parse(scu.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
            var exact = Math.Round(shortest, 2, MidpointRounding.AwayFromZero);
            return (exact == 0 ? 0m : exact).ToString("0.##", CultureInfo.InvariantCulture);
        }

        return Math.Round(scu, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static double TwoFigures(double value)
    {
        var magnitude = (int)Math.Floor(Math.Log10(value));
        var scale = Math.Pow(10, magnitude - 1);
        var rounded = Math.Round(value / scale, MidpointRounding.AwayFromZero) * scale;
        return Math.Round(rounded, Math.Clamp(1 - magnitude, 0, 15));
    }

    private static string Digits(double value) => value.ToString("#,0.##########", CultureInfo.InvariantCulture);
}
