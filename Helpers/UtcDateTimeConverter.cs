using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace WeatherBenchmark.Helpers;

/// <summary>
/// All times are stored in UTC. SQL Server's datetime2 keeps no time zone, so values read
/// back would be DateTimeKind.Unspecified; this marks them as UTC on the way in and out.
/// </summary>
public class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    toDb => toDb.Kind == DateTimeKind.Local ? toDb.ToUniversalTime() : toDb,
    fromDb => DateTime.SpecifyKind(fromDb, DateTimeKind.Utc));
