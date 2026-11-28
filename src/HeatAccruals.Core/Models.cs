namespace HeatAccruals.Core;

/// <summary>Seed варианта: группа 24, вариант 17, номер в журнале 4.</summary>
public static class VariantSeed
{
    public const int Group = 24, Variant = 17, JournalNumber = 4;
    public const int Value = Group * 10000 + Variant * 100 + JournalNumber; // 241704
}

/// <summary>Способ расчёта объёма.</summary>
public enum AccrualMethod { Meter, Norm }

/// <summary>Тариф: цена за 1 Гкал, действует с ValidFrom по ValidTo включительно (null = бессрочно).</summary>
public record Tariff(DateOnly ValidFrom, DateOnly? ValidTo, decimal PricePerGcal);

/// <summary>Входные данные расчёта за один месяц по одному лицевому счёту.</summary>
public record AccrualInput(
    int Year,
    int Month,
    decimal AreaM2,
    decimal NormGcalPerM2,
    decimal? PreviousReading,
    decimal? CurrentReading,
    bool MeterWorking,
    IReadOnlyList<Tariff> Tariffs);

/// <summary>Часть месяца, в которой действовал один тариф.</summary>
public record TariffSegment(DateOnly From, DateOnly To, int Days, decimal PricePerGcal, decimal Amount);

/// <summary>Результат расчёта.</summary>
public record AccrualResult(
    AccrualMethod Method,
    decimal VolumeGcal,
    decimal Amount,
    IReadOnlyList<TariffSegment> Segments);

/// <summary>Результат перерасчёта: новое начисление и разница с прежним.</summary>
public record RecalculationResult(AccrualResult NewAccrual, decimal Delta);
