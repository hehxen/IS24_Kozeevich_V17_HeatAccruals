namespace HeatAccruals.Core;

/// <summary>Алгоритмическое ядро: расчёт начислений за тепло и перерасчёты.</summary>
public class AccrualCalculator
{
    /// <summary>Рассчитывает начисление за месяц.</summary>
    /// <exception cref="ArgumentException">Некорректные входные данные.</exception>
    /// <exception cref="InvalidOperationException">Тарифы не покрывают месяц или пересекаются.</exception>
    public AccrualResult Calculate(AccrualInput input)
    {
        if (input.Month is < 1 or > 12) throw new ArgumentException("Месяц должен быть от 1 до 12.");
        if (input.NormGcalPerM2 < 0) throw new ArgumentException("Норматив не может быть отрицательным.");

        // 1. Выбор способа: по прибору, если он исправен и есть оба показания, иначе по нормативу.
        bool useMeter = input.MeterWorking && input.PreviousReading.HasValue && input.CurrentReading.HasValue;
        decimal volume;
        AccrualMethod method;
        if (useMeter)
        {
            decimal prev = input.PreviousReading!.Value, cur = input.CurrentReading!.Value;
            if (prev < 0 || cur < 0) throw new ArgumentException("Показания не могут быть отрицательными.");
            if (cur < prev) throw new ArgumentException("Текущее показание меньше предыдущего.");
            volume = cur - prev;
            method = AccrualMethod.Meter;
        }
        else
        {
            if (input.AreaM2 <= 0) throw new ArgumentException("Площадь должна быть больше нуля.");
            volume = input.AreaM2 * input.NormGcalPerM2;
            method = AccrualMethod.Norm;
        }

        // 2. Разбиение месяца по тарифам.
        var segments = BuildSegments(input, volume);
        decimal total = Round(segments.Sum(s => s.Amount));
        return new AccrualResult(method, volume, total, segments);
    }

    /// <summary>Перерасчёт: считает заново и возвращает разницу с прежней суммой.</summary>
    public RecalculationResult Recalculate(decimal previousAmount, AccrualInput corrected)
    {
        var fresh = Calculate(corrected);
        return new RecalculationResult(fresh, Round(fresh.Amount - previousAmount));
    }

    private static List<TariffSegment> BuildSegments(AccrualInput input, decimal volume)
    {
        var first = new DateOnly(input.Year, input.Month, 1);
        int daysInMonth = DateTime.DaysInMonth(input.Year, input.Month);
        var last = new DateOnly(input.Year, input.Month, daysInMonth);

        var segments = new List<TariffSegment>();
        var unrounded = new List<decimal>();
        int covered = 0;

        foreach (var t in input.Tariffs.OrderBy(t => t.ValidFrom))
        {
            var from = t.ValidFrom > first ? t.ValidFrom : first;
            var end = t.ValidTo ?? last;
            var to = end < last ? end : last;
            if (from > to) continue; // тариф не пересекается с месяцем
            if (t.PricePerGcal < 0) throw new ArgumentException("Тариф не может быть отрицательным.");

            int days = to.DayNumber - from.DayNumber + 1;
            covered += days;
            decimal amount = volume * days * t.PricePerGcal / daysInMonth;
            unrounded.Add(amount);
            segments.Add(new TariffSegment(from, to, days, t.PricePerGcal, Round(amount)));
        }

        if (covered != daysInMonth)
            throw new InvalidOperationException("Тарифы не покрывают месяц полностью или пересекаются.");

        // Чтобы сумма сегментов совпала с итогом, остаток округления относим на последний сегмент.
        decimal total = Round(unrounded.Sum());
        decimal withoutLast = segments.Take(segments.Count - 1).Sum(s => s.Amount);
        var lastSeg = segments[^1];
        segments[^1] = lastSeg with { Amount = total - withoutLast };
        return segments;
    }

    private static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
}
