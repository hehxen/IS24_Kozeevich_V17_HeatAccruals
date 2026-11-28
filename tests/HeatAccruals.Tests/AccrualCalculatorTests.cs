using HeatAccruals.Core;
using Xunit;

namespace HeatAccruals.Tests;

public class AccrualCalculatorTests
{
    private static readonly Tariff Flat = new(new DateOnly(2026, 1, 1), null, 2000m);
    private readonly AccrualCalculator _calc = new();

    private static AccrualInput Input(decimal? prev, decimal? cur, bool working = true,
        decimal area = 50m, decimal norm = 0.02m, params Tariff[] tariffs) =>
        new(2026, 11, area, norm, prev, cur, working, tariffs.Length > 0 ? tariffs : new[] { Flat });

    [Fact] // 1. Обычный расчёт по прибору
    public void Meter_BasicConsumption()
    {
        var r = _calc.Calculate(Input(100m, 110.5m));
        Assert.Equal(AccrualMethod.Meter, r.Method);
        Assert.Equal(10.5m, r.VolumeGcal);
        Assert.Equal(21000m, r.Amount);
    }

    [Fact] // 2. Нет показаний: расчёт по нормативу
    public void Norm_WhenNoReadings()
    {
        var r = _calc.Calculate(Input(null, null));
        Assert.Equal(AccrualMethod.Norm, r.Method);
        Assert.Equal(1m, r.VolumeGcal);
        Assert.Equal(2000m, r.Amount);
    }

    [Fact] // 3. Прибор неисправен: норматив, даже если показания есть
    public void Norm_WhenMeterBroken()
    {
        var r = _calc.Calculate(Input(100m, 110m, working: false));
        Assert.Equal(AccrualMethod.Norm, r.Method);
    }

    [Fact] // 4. Нулевое потребление
    public void Meter_ZeroConsumption()
    {
        var r = _calc.Calculate(Input(100m, 100m));
        Assert.Equal(0m, r.Amount);
    }

    [Fact] // 5. Показание меньше предыдущего
    public void Throws_WhenCurrentLessThanPrevious() =>
        Assert.Throws<ArgumentException>(() => _calc.Calculate(Input(100m, 90m)));

    [Fact] // 6. Отрицательное показание
    public void Throws_WhenNegativeReading() =>
        Assert.Throws<ArgumentException>(() => _calc.Calculate(Input(-1m, 5m)));

    [Fact] // 7. Нулевая площадь при расчёте по нормативу
    public void Throws_WhenAreaZeroForNorm() =>
        Assert.Throws<ArgumentException>(() => _calc.Calculate(Input(null, null, area: 0m)));

    [Fact] // 8. Смена тарифа посреди месяца (ноябрь, 30 дней: по 15 дней на каждый тариф)
    public void SplitsMonth_WhenTariffChangesMidMonth()
    {
        var a = new Tariff(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 15), 1000m);
        var b = new Tariff(new DateOnly(2026, 11, 16), null, 2000m);
        var r = _calc.Calculate(Input(0m, 3m, tariffs: new[] { a, b }));
        Assert.Equal(2, r.Segments.Count);
        Assert.Equal(1500m, r.Segments[0].Amount);
        Assert.Equal(3000m, r.Segments[1].Amount);
        Assert.Equal(4500m, r.Amount);
    }

    [Fact] // 9. Дыра между тарифами
    public void Throws_WhenTariffGap()
    {
        var a = new Tariff(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 10), 1000m);
        var b = new Tariff(new DateOnly(2026, 11, 20), null, 2000m);
        Assert.Throws<InvalidOperationException>(() =>
            _calc.Calculate(Input(0m, 1m, tariffs: new[] { a, b })));
    }

    [Fact] // 10. Пересечение тарифов
    public void Throws_WhenTariffsOverlap()
    {
        var a = new Tariff(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 20), 1000m);
        var b = new Tariff(new DateOnly(2026, 11, 15), null, 2000m);
        Assert.Throws<InvalidOperationException>(() =>
            _calc.Calculate(Input(0m, 1m, tariffs: new[] { a, b })));
    }

    [Fact] // 11. Округление до копеек: 0.333 * 1234.56 = 411.10848 -> 411.11
    public void RoundsToKopecks()
    {
        var t = new Tariff(new DateOnly(2026, 1, 1), null, 1234.56m);
        var r = _calc.Calculate(Input(0m, 0.333m, tariffs: new[] { t }));
        Assert.Equal(411.11m, r.Amount);
    }

    [Fact] // 12. Перерасчёт: исправили показание, получилась доплата
    public void Recalculation_ReturnsPositiveDelta()
    {
        var r = _calc.Recalculate(21000m, Input(100m, 112m));
        Assert.Equal(24000m, r.NewAccrual.Amount);
        Assert.Equal(3000m, r.Delta);
    }

    [Fact] // 13. Перерасчёт в меньшую сторону
    public void Recalculation_ReturnsNegativeDelta()
    {
        var r = _calc.Recalculate(21000m, Input(100m, 108m));
        Assert.Equal(-5000m, r.Delta);
    }

    [Fact] // 14. Сумма сегментов равна итогу
    public void SegmentsSumEqualsTotal()
    {
        var a = new Tariff(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 9), 1111.11m);
        var b = new Tariff(new DateOnly(2026, 11, 10), null, 2222.22m);
        var r = _calc.Calculate(Input(0m, 1.37m, tariffs: new[] { a, b }));
        Assert.Equal(r.Amount, r.Segments.Sum(s => s.Amount));
    }

    [Fact] // 15. Seed варианта
    public void VariantSeed_Is241704() => Assert.Equal(241704, VariantSeed.Value);
}
