using Dapper;
using HeatAccruals.Core;
using Npgsql;

namespace HeatAccruals.Api;

internal record TariffSeed(int Id, DateTime From, DateTime? To, Tariff T);

/// <summary>Генератор синтетических данных. Все случайные числа берутся из Random(241704),
/// поэтому при каждом запуске получаются одни и те же данные.</summary>
public static class Seeder
{
    public static async Task<object> RunAsync(NpgsqlDataSource db)
    {
        var rng = new Random(VariantSeed.Value);
        var calc = new AccrualCalculator();
        await using var c = await db.OpenConnectionAsync();
        if (await c.ExecuteScalarAsync<int>("SELECT count(*) FROM roles") == 0)
            throw new InvalidOperationException("Сначала выполните db/seed_reference.sql");
        await using var tx = await c.BeginTransactionAsync();

        await c.ExecuteAsync(
            "TRUNCATE receipts, repair_requests, recalculations, accruals, readings, meters, accounts, buildings, norms, tariffs, users RESTART IDENTITY CASCADE",
            transaction: tx);

        async Task<int> RefId(string table, string name) =>
            await c.ExecuteScalarAsync<int>($"SELECT id FROM {table} WHERE name = @n", new { n = name }, tx);
        async Task<int> Insert(string sql, object p) =>
            await c.ExecuteScalarAsync<int>(sql, p, tx);
        string NewHash()
        {
            var salt = new byte[16];
            rng.NextBytes(salt);
            return PasswordHasher.Hash("Pass123!", salt);
        }

        // Пользователи
        const string userSql = "INSERT INTO users (login, password_hash, full_name_synthetic, role_id) VALUES (@l, @h, @n, @r) RETURNING id";
        var operatorId = await Insert(userSql, new { l = "operator", h = NewHash(), n = "Оператор Тестовый", r = await RefId("roles", "Оператор") });
        await Insert(userSql, new { l = "admin", h = NewHash(), n = "Администратор Тестовый", r = await RefId("roles", "Администратор") });
        var roleSub = await RefId("roles", "Абонент");
        var subscriberIds = new List<int>();
        for (var i = 1; i <= 10; i++)
            subscriberIds.Add(await Insert(userSql, new { l = $"ls-{i:D4}", h = NewHash(), n = $"Абонент {i:D4}", r = roleSub }));

        // Дома и нормативы
        var cats = (await c.QueryAsync<int>("SELECT id FROM building_categories ORDER BY id", transaction: tx)).ToList();
        var normByCat = new Dictionary<int, decimal>();
        for (var k = 0; k < cats.Count; k++)
        {
            var n = 0.0165m + k * 0.003m;
            normByCat[cats[k]] = n;
            await c.ExecuteAsync("INSERT INTO norms (category_id, gcal_per_m2, valid_from) VALUES (@c, @n, @f)",
                new { c = cats[k], n, f = new DateTime(2026, 1, 1) }, tx);
        }
        var buildings = new List<(int Id, int Cat)>();
        for (var b = 0; b < 4; b++)
        {
            var cat = cats[b % cats.Count];
            var id = await Insert("INSERT INTO buildings (code, category_id, heated_area) VALUES (@code, @cat, @area) RETURNING id",
                new { code = $"Д-{b + 1:D3}", cat, area = (decimal)rng.Next(2000, 6000) });
            buildings.Add((id, cat));
        }

        // Тарифы: смена посреди июля, чтобы показать разбиение месяца
        var tariffs = new List<TariffSeed>();
        foreach (var (price, from, to) in new[]
        {
            (2450.00m, new DateTime(2026, 1, 1), (DateTime?)new DateTime(2026, 7, 15)),
            (2620.00m, new DateTime(2026, 7, 16), (DateTime?)null)
        })
        {
            var id = await Insert("INSERT INTO tariffs (price_per_gcal, valid_from, valid_to) VALUES (@p, @f, @t) RETURNING id",
                new { p = price, f = from, t = to });
            tariffs.Add(new TariffSeed(id, from, to,
                new Tariff(DateOnly.FromDateTime(from), to is null ? null : DateOnly.FromDateTime(to.Value), price)));
        }
        var tariffList = tariffs.Select(t => t.T).ToList();

        // Лицевые счета, приборы, показания, начисления
        var sourceApp = await RefId("reading_sources", "Приложение");
        var meterOk = await RefId("meter_statuses", "Работает");
        var reasonId = await RefId("recalc_reasons", "Ошибка показания");
        var factors = new[] { 1.6, 1.5, 1.2, 0.8, 0.3, 0.1, 0.1, 0.1, 0.3, 0.8, 1.3, 1.6 };
        var readingCount = 0;
        var accrualCount = 0;
        var accountIds = new List<int>();

        async Task AddReading(int meterId, DateTime period, decimal value)
        {
            await c.ExecuteAsync("INSERT INTO readings (meter_id, period, value_gcal, source_id) VALUES (@m, @p, @v, @s)",
                new { m = meterId, p = period, v = value, s = sourceApp }, tx);
            readingCount++;
        }

        for (var i = 0; i < 10; i++)
        {
            var building = buildings[i % buildings.Count];
            var area = rng.Next(35, 91);
            var hasMeter = i % 5 != 4; // счета 5 и 10 без прибора: расчёт по нормативу
            var accId = await Insert(
                "INSERT INTO accounts (number, user_id, building_id, area_m2, has_meter) VALUES (@n, @u, @b, @a, @h) RETURNING id",
                new { n = $"ЛС-{i + 1:D4}", u = subscriberIds[i], b = building.Id, a = (decimal)area, h = hasMeter });
            accountIds.Add(accId);

            int? meterId = null;
            decimal value = rng.Next(100, 300);
            if (hasMeter)
            {
                meterId = await Insert(
                    "INSERT INTO meters (account_id, serial_code, status_id, next_verification_date) VALUES (@a, @s, @st, @d) RETURNING id",
                    new { a = accId, s = $"ТС-{i + 1:D4}", st = meterOk, d = new DateTime(2030, 1, 1).AddDays(rng.Next(0, 365)) });
                await AddReading(meterId.Value, new DateTime(2025, 12, 1), value);
            }

            var norm = normByCat[building.Cat];
            for (var m = 1; m <= 10; m++)
            {
                decimal? prev = null, cur = null;
                if (meterId is not null)
                {
                    prev = value;
                    value += Math.Round((decimal)(area * 0.02 * factors[m - 1] * (0.9 + rng.NextDouble() * 0.2)), 3);
                    cur = value;
                    await AddReading(meterId.Value, new DateTime(2026, m, 1), value);
                }

                var res = calc.Calculate(new AccrualInput(2026, m, area, norm, prev, cur, hasMeter, tariffList));
                var last = new DateTime(2026, m, DateTime.DaysInMonth(2026, m));
                var tariffId = tariffs.First(t => t.From <= last && (t.To == null || t.To >= last)).Id;
                var accrualId = await Insert(
                    "INSERT INTO accruals (account_id, period, method, volume_gcal, tariff_id, amount) VALUES (@a, @p, @m, @v, @t, @s) RETURNING id",
                    new { a = accId, p = new DateTime(2026, m, 1), m = res.Method == AccrualMethod.Meter ? "meter" : "norm", v = res.VolumeGcal, t = tariffId, s = res.Amount });
                accrualCount++;

                if (m == 10 && i < 3) // по одному перерасчёту за октябрь у трёх счетов
                {
                    var delta = Math.Round((decimal)(rng.NextDouble() * 600 - 200), 2);
                    await c.ExecuteAsync(
                        "INSERT INTO recalculations (accrual_id, reason_id, delta_amount, created_by) VALUES (@a, @r, @d, @u)",
                        new { a = accrualId, r = reasonId, d = delta, u = operatorId }, tx);
                }
            }
        }

        // Заявки
        var statuses = new[] { await RefId("request_statuses", "Новая"), await RefId("request_statuses", "В работе"), await RefId("request_statuses", "Закрыта") };
        var texts = new[] { "Не горит индикатор", "Ошибка показаний на дисплее", "Замена батареи" };
        for (var k = 0; k < 3; k++)
            await c.ExecuteAsync("INSERT INTO repair_requests (account_id, description, status_id, closed_at) VALUES (@a, @d, @s, @c)",
                new { a = accountIds[k], d = texts[k], s = statuses[k], c = k == 2 ? new DateTime(2026, 11, 20) : (DateTime?)null }, tx);

        await tx.CommitAsync();
        return new
        {
            seed = VariantSeed.Value,
            users = 12,
            accounts = accountIds.Count,
            readings = readingCount,
            accruals = accrualCount,
            note = "Логины ls-0001..ls-0010, operator, admin. Пароль для всех: Pass123!"
        };
    }
}
