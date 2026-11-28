using System.Globalization;
using System.Security.Claims;
using Dapper;
using HeatAccruals.Core;
using Npgsql;

namespace HeatAccruals.Api;

public static class Endpoints
{
    private const string Operator = "Оператор";
    private const string Admin = "Администратор";

    private static int UserId(ClaimsPrincipal u) => int.Parse(u.FindFirst(ClaimTypes.NameIdentifier)!.Value);
    private static bool IsStaff(ClaimsPrincipal u) => u.IsInRole(Operator) || u.IsInRole(Admin);

    /// <summary>Сотрудник видит любые счета, абонент только свои.</summary>
    private static async Task<bool> CanAccessAccountAsync(NpgsqlConnection c, ClaimsPrincipal u, int accountId) =>
        IsStaff(u) || await c.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM accounts WHERE id = @a AND user_id = @u", new { a = accountId, u = UserId(u) }) > 0;

    private static IResult Forbidden() => Results.StatusCode(StatusCodes.Status403Forbidden);

    public static void MapApi(this WebApplication app)
    {
        // 1. Вход: выдаёт токен
        app.MapPost("/auth/login", async (NpgsqlDataSource db, IConfiguration cfg, LoginRequest req) =>
        {
            await using var c = await db.OpenConnectionAsync();
            var u = await c.QuerySingleOrDefaultAsync<UserRow>(
                "SELECT u.id, u.password_hash, r.name AS role FROM users u JOIN roles r ON r.id = u.role_id WHERE u.login = @login",
                new { login = req.Login });
            if (u is null || !PasswordHasher.Verify(req.Password, u.PasswordHash))
                return Results.Unauthorized();
            var accountIds = (await c.QueryAsync<int>(
                "SELECT id FROM accounts WHERE user_id = @id ORDER BY id", new { id = u.Id })).ToList();
            var token = TokenService.Create(cfg, u.Id, u.Role);
            return Results.Ok(new { token, userId = u.Id, role = u.Role, accountIds });
        }).WithTags("Auth");

        // 2. Лицевой счёт и приборы
        app.MapGet("/accounts/{id:int}", async (NpgsqlDataSource db, ClaimsPrincipal user, int id) =>
        {
            await using var c = await db.OpenConnectionAsync();
            var acc = await c.QuerySingleOrDefaultAsync<AccountInfo>(
                "SELECT a.id, a.number, a.area_m2, a.has_meter, b.code AS building_code FROM accounts a JOIN buildings b ON b.id = a.building_id WHERE a.id = @id",
                new { id });
            if (acc is null) return Results.NotFound(new { error = "Лицевой счёт не найден." });
            if (!await CanAccessAccountAsync(c, user, id)) return Forbidden();
            var meters = await c.QueryAsync<MeterInfo>(
                "SELECT m.id, m.serial_code, s.name AS status, m.next_verification_date FROM meters m JOIN meter_statuses s ON s.id = m.status_id WHERE m.account_id = @id ORDER BY m.id",
                new { id });
            return Results.Ok(new { account = acc, meters });
        }).RequireAuthorization().WithTags("Accounts");

        // 3. Передать показание
        app.MapPost("/readings", async (NpgsqlDataSource db, ClaimsPrincipal user, ReadingRequest req) =>
        {
            if (req.Month is < 1 or > 12 || req.Year is < 2000 or > 2100)
                return Results.BadRequest(new { error = "Некорректный период." });
            if (req.Value < 0)
                return Results.BadRequest(new { error = "Показание не может быть отрицательным." });
            var period = new DateTime(req.Year, req.Month, 1);
            await using var c = await db.OpenConnectionAsync();
            var accountId = await c.ExecuteScalarAsync<int?>("SELECT account_id FROM meters WHERE id = @id", new { id = req.MeterId });
            if (accountId is null) return Results.NotFound(new { error = "Прибор не найден." });
            if (!await CanAccessAccountAsync(c, user, accountId.Value)) return Forbidden();
            if (await c.ExecuteScalarAsync<int>("SELECT count(*) FROM readings WHERE meter_id = @m AND period = @p", new { m = req.MeterId, p = period }) > 0)
                return Results.Conflict(new { error = "Показание за этот период уже передано." });
            var prev = await c.ExecuteScalarAsync<decimal?>(
                "SELECT value_gcal FROM readings WHERE meter_id = @m AND period < @p AND is_valid ORDER BY period DESC LIMIT 1",
                new { m = req.MeterId, p = period });
            if (prev.HasValue && req.Value < prev.Value)
                return Results.BadRequest(new { error = "Показание меньше предыдущего." });
            var id = await c.ExecuteScalarAsync<int>(
                "INSERT INTO readings (meter_id, period, value_gcal, source_id, photo_path) VALUES (@m, @p, @v, (SELECT id FROM reading_sources WHERE name = 'Приложение'), @photo) RETURNING id",
                new { m = req.MeterId, p = period, v = req.Value, photo = req.PhotoPath });
            return Results.Created($"/readings/{id}", new { id });
        }).RequireAuthorization().WithTags("Readings");

        // 4. История начислений
        app.MapGet("/accounts/{id:int}/accruals", async (NpgsqlDataSource db, ClaimsPrincipal user, int id) =>
        {
            await using var c = await db.OpenConnectionAsync();
            if (!await CanAccessAccountAsync(c, user, id)) return Forbidden();
            var rows = await c.QueryAsync<AccrualHistoryItem>(
                @"SELECT a.id, a.period, a.method, a.volume_gcal, a.amount,
                         COALESCE((SELECT sum(r.delta_amount) FROM recalculations r WHERE r.accrual_id = a.id), 0) AS recalc_delta
                  FROM accruals a WHERE a.account_id = @id ORDER BY a.period DESC", new { id });
            var items = rows.Select(a => new
            {
                a.Id,
                period = a.Period.ToString("yyyy-MM"),
                a.Method,
                a.VolumeGcal,
                a.Amount,
                a.RecalcDelta,
                total = a.Amount + a.RecalcDelta
            });
            return Results.Ok(items);
        }).RequireAuthorization().WithTags("Accruals");

        // 5. Рассчитать начисление (только сотрудник)
        app.MapPost("/accruals/calculate", async (NpgsqlDataSource db, AccrualCalculator calc, CalculateRequest req) =>
        {
            await using var c = await db.OpenConnectionAsync();
            var (input, error) = await BuildInputAsync(c, req.AccountId, req.Year, req.Month, null);
            if (input is null) return Results.BadRequest(new { error });
            var period = new DateTime(req.Year, req.Month, 1);
            if (await c.ExecuteScalarAsync<int>("SELECT count(*) FROM accruals WHERE account_id = @a AND period = @p", new { a = req.AccountId, p = period }) > 0)
                return Results.Conflict(new { error = "Начисление уже есть, используйте перерасчёт." });
            AccrualResult res;
            try { res = calc.Calculate(input); }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            { return Results.UnprocessableEntity(new { error = ex.Message }); }
            var tariffs = await GetTariffsAsync(c);
            var id = await c.ExecuteScalarAsync<int>(
                "INSERT INTO accruals (account_id, period, method, volume_gcal, tariff_id, amount) VALUES (@a, @p, @m, @v, @t, @s) RETURNING id",
                new
                {
                    a = req.AccountId,
                    p = period,
                    m = res.Method == AccrualMethod.Meter ? "meter" : "norm",
                    v = res.VolumeGcal,
                    t = TariffIdAt(tariffs, req.Year, req.Month),
                    s = res.Amount
                });
            return Results.Ok(new { id, method = res.Method.ToString(), volumeGcal = res.VolumeGcal, amount = res.Amount, segments = res.Segments });
        }).RequireAuthorization(p => p.RequireRole(Operator, Admin)).WithTags("Accruals");

        // 6. Перерасчёт (только сотрудник, автор берётся из токена)
        app.MapPost("/accruals/{id:int}/recalculate", async (NpgsqlDataSource db, AccrualCalculator calc, ClaimsPrincipal user, int id, RecalculateRequest req) =>
        {
            await using var c = await db.OpenConnectionAsync();
            var acc = await c.QuerySingleOrDefaultAsync<AccrualRow>(
                "SELECT id, account_id, period, amount FROM accruals WHERE id = @id", new { id });
            if (acc is null) return Results.NotFound(new { error = "Начисление не найдено." });
            if (await c.ExecuteScalarAsync<int>("SELECT count(*) FROM recalc_reasons WHERE id = @r", new { r = req.ReasonId }) == 0)
                return Results.BadRequest(new { error = "Неизвестная причина перерасчёта." });

            var (input, error) = await BuildInputAsync(c, acc.AccountId, acc.Period.Year, acc.Period.Month, req.CorrectedCurrentReading);
            if (input is null) return Results.BadRequest(new { error });
            AccrualResult res;
            try { res = calc.Calculate(input); }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            { return Results.UnprocessableEntity(new { error = ex.Message }); }

            var current = await c.ExecuteScalarAsync<decimal>(
                "SELECT amount + COALESCE((SELECT sum(delta_amount) FROM recalculations WHERE accrual_id = @id), 0) FROM accruals WHERE id = @id", new { id });
            var delta = Math.Round(res.Amount - current, 2, MidpointRounding.AwayFromZero);
            if (delta == 0) return Results.BadRequest(new { error = "Сумма не изменилась, перерасчёт не нужен." });

            await using var tx = await c.BeginTransactionAsync();
            if (req.CorrectedCurrentReading is not null)
            {
                var meterId = await c.ExecuteScalarAsync<int?>(
                    "SELECT id FROM meters WHERE account_id = @a ORDER BY id LIMIT 1", new { a = acc.AccountId }, tx);
                if (meterId is not null)
                    await c.ExecuteAsync("UPDATE readings SET value_gcal = @v WHERE meter_id = @m AND period = @p",
                        new { v = req.CorrectedCurrentReading, m = meterId, p = new DateTime(acc.Period.Year, acc.Period.Month, 1) }, tx);
            }
            await c.ExecuteAsync(
                "INSERT INTO recalculations (accrual_id, reason_id, delta_amount, created_by) VALUES (@a, @r, @d, @u)",
                new { a = id, r = req.ReasonId, d = delta, u = UserId(user) }, tx);
            await tx.CommitAsync();
            return Results.Ok(new { oldAmount = current, newAmount = res.Amount, delta });
        }).RequireAuthorization(p => p.RequireRole(Operator, Admin)).WithTags("Accruals");

        // 7. Заявка о неисправности
        app.MapPost("/repair-requests", async (NpgsqlDataSource db, ClaimsPrincipal user, RepairRequestCreate req) =>
        {
            if (string.IsNullOrWhiteSpace(req.Description))
                return Results.BadRequest(new { error = "Опишите неисправность." });
            await using var c = await db.OpenConnectionAsync();
            if (await c.ExecuteScalarAsync<int>("SELECT count(*) FROM accounts WHERE id = @a", new { a = req.AccountId }) == 0)
                return Results.NotFound(new { error = "Лицевой счёт не найден." });
            if (!await CanAccessAccountAsync(c, user, req.AccountId)) return Forbidden();
            if (req.MeterId is not null &&
                await c.ExecuteScalarAsync<int>("SELECT count(*) FROM meters WHERE id = @m AND account_id = @a", new { m = req.MeterId, a = req.AccountId }) == 0)
                return Results.BadRequest(new { error = "Прибор не принадлежит этому лицевому счёту." });
            var id = await c.ExecuteScalarAsync<int>(
                "INSERT INTO repair_requests (account_id, meter_id, description, status_id) VALUES (@a, @m, @d, (SELECT id FROM request_statuses WHERE name = 'Новая')) RETURNING id",
                new { a = req.AccountId, m = req.MeterId, d = req.Description.Trim() });
            return Results.Created($"/repair-requests/{id}", new { id, status = "Новая" });
        }).RequireAuthorization().WithTags("Repair requests");

        // 8. Квитанция (данные; PDF будет к КТ-5)
        app.MapGet("/accounts/{id:int}/receipt/{period}", async (NpgsqlDataSource db, ClaimsPrincipal user, int id, string period) =>
        {
            if (!DateTime.TryParseExact(period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var p))
                return Results.BadRequest(new { error = "Формат периода: гггг-мм, например 2026-10." });
            await using var c = await db.OpenConnectionAsync();
            if (!await CanAccessAccountAsync(c, user, id)) return Forbidden();
            var r = await c.QuerySingleOrDefaultAsync<ReceiptRow>(
                @"SELECT a.id, ac.number, a.volume_gcal, a.amount,
                         COALESCE((SELECT sum(x.delta_amount) FROM recalculations x WHERE x.accrual_id = a.id), 0) AS recalc_delta
                  FROM accruals a JOIN accounts ac ON ac.id = a.account_id
                  WHERE a.account_id = @id AND a.period = @p", new { id, p });
            if (r is null) return Results.NotFound(new { error = "За этот период начисления нет." });
            return Results.Ok(new
            {
                account = r.Number,
                period,
                volumeGcal = r.VolumeGcal,
                amount = r.Amount,
                recalcDelta = r.RecalcDelta,
                total = r.Amount + r.RecalcDelta,
                note = "PDF-квитанция будет добавлена к КТ-5"
            });
        }).RequireAuthorization().WithTags("Receipts");
    }

    private static async Task<List<TariffRow>> GetTariffsAsync(NpgsqlConnection c) =>
        (await c.QueryAsync<TariffRow>("SELECT id, valid_from, valid_to, price_per_gcal FROM tariffs ORDER BY valid_from")).ToList();

    private static int? TariffIdAt(List<TariffRow> tariffs, int year, int month)
    {
        var last = new DateTime(year, month, DateTime.DaysInMonth(year, month));
        return tariffs
            .Where(t => t.ValidFrom <= last && (t.ValidTo is null || t.ValidTo >= last))
            .Select(t => (int?)t.Id)
            .FirstOrDefault();
    }

    /// <summary>Собирает входные данные расчёта из БД: площадь, норматив, показания, тарифы.</summary>
    private static async Task<(AccrualInput? Input, string? Error)> BuildInputAsync(
        NpgsqlConnection c, int accountId, int year, int month, decimal? currentOverride)
    {
        if (month is < 1 or > 12 || year is < 2000 or > 2100) return (null, "Некорректный период.");
        var acc = await c.QuerySingleOrDefaultAsync<AccountRow>(
            "SELECT a.id, a.area_m2, a.has_meter, b.category_id FROM accounts a JOIN buildings b ON b.id = a.building_id WHERE a.id = @id",
            new { id = accountId });
        if (acc is null) return (null, "Лицевой счёт не найден.");

        var first = new DateTime(year, month, 1);
        var norm = await c.ExecuteScalarAsync<decimal?>(
            "SELECT gcal_per_m2 FROM norms WHERE category_id = @cat AND valid_from <= @d AND (valid_to IS NULL OR valid_to >= @d) ORDER BY valid_from DESC LIMIT 1",
            new { cat = acc.CategoryId, d = first });
        if (norm is null) return (null, "Нет норматива на этот период.");

        decimal? prev = null, cur = null;
        var working = false;
        if (acc.HasMeter)
        {
            var meter = await c.QueryFirstOrDefaultAsync<MeterRow>(
                "SELECT m.id, s.name AS status FROM meters m JOIN meter_statuses s ON s.id = m.status_id WHERE m.account_id = @a ORDER BY m.id LIMIT 1",
                new { a = accountId });
            if (meter is not null)
            {
                working = meter.Status == "Работает";
                const string sql = "SELECT value_gcal FROM readings WHERE meter_id = @m AND period = @p AND is_valid";
                prev = await c.ExecuteScalarAsync<decimal?>(sql, new { m = meter.Id, p = first.AddMonths(-1) });
                cur = currentOverride ?? await c.ExecuteScalarAsync<decimal?>(sql, new { m = meter.Id, p = first });
            }
        }

        var tariffs = (await GetTariffsAsync(c)).Select(t => t.ToTariff()).ToList();
        return (new AccrualInput(year, month, acc.AreaM2, norm.Value, prev, cur, working, tariffs), null);
    }
}
