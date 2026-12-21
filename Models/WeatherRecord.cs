using System.ComponentModel.DataAnnotations;


namespace WeatherBenchmark.Models;

public enum WeatherSource
{
    OpenMeteoEcmwf = 1,
    OpenMeteoGfs = 2,
    OpenWeatherMap = 3,
    WeatherApi = 4,
    MetNo = 5,
    GeoDataUA = 6
}

public enum WeatherRecordType
{
    Forecast = 1, // Прогноз на майбутнє
    Actual = 2    // Фактична погода (замір на поточний момент)
}

public class WeatherRecord
{
    [Key]
    public long Id { get; set; }

    /// <summary>
    /// Main idea. We can receive a bulk of records for 16 days forecast, we need mark of all them as one bulk.
    /// Because next day we will receive new bulk of records for 16 days forecast, and later we can compare days of forecasts from different bulks.
    /// For example, day 10 of forecast, we can compare with day 5 in just 5 days.
    /// And we will be able to create a chart -> where we will find out from which day the forecast fly out to the space. This is IDEA.
    /// Forecasts ONLY.
    /// </summary>
    /// <remarks>
    /// The UTC day the forecast was fetched (midnight UTC). One bulk per day per location and source:
    /// when the forecast job runs again on the same day, that day's bulk is replaced (see ForecastJob).
    /// Null for current conditions (Actual).
    /// </remarks>
    public DateTime? BulkId { get; set; }

    // --- Прив'язка до локації та джерела ---
    public int LocationId { get; set; }
    public Location Location { get; set; } = null!;

    public WeatherSource Source { get; set; }
    public WeatherRecordType RecordType { get; set; }

    // --- Часові мітки (зберігаємо виключно в UTC) ---
    /// <summary>Коли ми зробили запит до API (UTC)</summary>
    public DateTime FetchedAtUtc { get; set; }

    /// <summary>На який час цей прогноз або замір (UTC)</summary>
    public DateTime TargetTimeUtc { get; set; }

    /// <summary>Горизонт прогнозу в годинах (0 для фактичної погоди)</summary>
    public int LeadTimeHours { get; set; }

    /// <summary>Тривалість інтервалу в годинах (1 для погодинного, 3 для OWM, 24 для денного)</summary>
    public int IntervalHours { get; set; } = 1;

    // --- Температура (°C) ---
    public double TemperatureC { get; set; }
    public double? FeelsLikeC { get; set; }
    public double? MinTemperatureC { get; set; } // Для денних прогнозів
    public double? MaxTemperatureC { get; set; } // Для денних прогнозів

    // --- Опади (мм та %) ---
    /// <summary>Загальна кількість опадів за інтервал (дощ + сніг у водному еквіваленті), мм</summary>
    public double PrecipitationMm { get; set; }
    public double? RainMm { get; set; }
    public double? SnowMm { get; set; }

    /// <summary>Ймовірність опадів (0 - 100%)</summary>
    public int? PrecipitationProbabilityPercent { get; set; }

    // --- Вітер (м/с та градуси) ---
    public double WindSpeedMs { get; set; }
    public double? WindGustMs { get; set; }
    /// <summary>Напрямок вітру в градусах (0 - 360)</summary>
    public int? WindDirectionDeg { get; set; }

    // --- Атмосферні показники ---
    /// <summary>Відносна вологість (0 - 100%)</summary>
    public int? HumidityPercent { get; set; }
    /// <summary>Атмосферний тиск на рівні моря, гПа (hPa)</summary>
    public double? PressureHpa { get; set; }
    /// <summary>Загальна хмарність (0 - 100%)</summary>
    public int? CloudCoverPercent { get; set; }
    /// <summary>Видимість у метрах</summary>
    public int? VisibilityMeters { get; set; }
    public double? UvIndex { get; set; }

    // --- Стан погоди ---
    /// <summary>Стандартизований код погоди WMO (0 - 99)</summary>
    public int? WeatherCode { get; set; }

    /// <summary>Текстовий опис від провайдера (напр. "невеликий дощ")</summary>
    [MaxLength(150)]
    public string? ConditionText { get; set; }
}
