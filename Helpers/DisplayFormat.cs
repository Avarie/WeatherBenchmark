using System.Globalization;

namespace WeatherBenchmark.Helpers;

/// <summary>
/// How values are written on the pages. Invariant culture, so a server set to another
/// language still shows "5.3" and "Sun 20 Dec", like the rest of the (English) site.
/// </summary>
public static class DisplayFormat
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly string[] CompassPoints = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];

    /// <summary>One decimal: 5.3.</summary>
    public static string Number(double value) => value.ToString("0.0", Invariant);

    /// <summary>A UTC time in the given time zone: "Sun 20 Dec, 18:15".</summary>
    public static string LocalTime(DateTime utc, TimeZoneInfo timeZone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), timeZone)
            .ToString("ddd d MMM, HH:mm", Invariant);

    /// <summary>Wind direction in degrees as one of 8 compass points: 150 → "SE".</summary>
    public static string Compass(int degrees) =>
        CompassPoints[(int)Math.Round(((degrees % 360) + 360) % 360 / 45.0) % 8];
}
