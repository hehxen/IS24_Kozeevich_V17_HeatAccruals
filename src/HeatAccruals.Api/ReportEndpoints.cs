using System.Globalization;
using System.Security.Claims;
using Dapper;
using Npgsql;

namespace HeatAccruals.Api;

public static class ReportEndpoints
{
    private const string Operator = "Оператор";
    private const string Admin = "Администратор";

    private static int UserId(ClaimsPrincipal u) => int.Parse(u.FindFirst(ClaimTypes.NameIdentifier)!.Value);
    private static bool IsStaff(ClaimsPrincipal u) => u.IsInRole(Operator) || u.IsInRole(Admin);

    private static async Task<bool> CanAccessAsync(NpgsqlConnection c, ClaimsPrincipal u, int accountId) =>
        IsStaff(u) || await c.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM accounts WHERE id = @a AND user_id = @u", new { a = accountId, u = UserId(u) }) > 0;

    private static bool TryParsePeriod(string period, out DateTime p) =>
        DateTime.TryParseExact(period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out p);

    public static void MapReports(this WebApplication app)
    {
        // Квитанция PDF: абонент скачивает свою, сотрудник любую
        app.MapGet("/accounts/{id:int}/receipt/{period}/pdf", async (NpgsqlDataSource db, ClaimsPrincipal user, int id, string period) =>
        {
            if (!TryParsePeriod(period, out var p))
                return Results.BadRequest(new { error = "Формат периода: гггг-мм, например 2026-10." });
            await using var c = await db.OpenConnectionAsync();
            if (!await CanAccessAsync(c, user, id)) return Results.StatusCode(StatusCodes.Status403Forbidden);

            var r = await c.QuerySingleOrDefaultAsync<ReceiptFull>(
                @"SELECT a.id, ac.number, b.code AS building_code, ac.area_m2, a.period, a.method, a.volume_gcal, a.amount, t.price_per_gcal
                  FROM accruals a
                  JOIN accounts ac ON ac.id = a.account_id
                  JOIN buildings b ON b.id = ac.building_id
                  JOIN tariffs t ON t.id = a.tariff_id
                  WHERE a.account_id = @id AND a.period = @p", new { id, p });
            if (r is null) return Results.NotFound(new { error = "За этот период начисления нет." });

            var recalcs = (await c.QueryAsync<RecalcLine>(
                @"SELECT rr.name AS reason, x.delta_amount
                  FROM recalculations x JOIN recalc_reasons rr ON rr.id = x.reason_id
                  WHERE x.accrual_id = @aid ORDER BY x.created_at", new { aid = r.Id })).ToList();

            var bytes = ReceiptPdf.Generate(r, recalcs);
            await c.ExecuteAsync(
                @"INSERT INTO receipts (account_id, period, total, pdf_path) VALUES (@a, @p, @t, NULL)
                  ON CONFLICT (account_id, period) DO UPDATE SET total = EXCLUDED.total, created_at = NOW()",
                new { a = id, p, t = r.Amount + recalcs.Sum(x => x.DeltaAmount) });
            return Results.File(bytes, "application/pdf", $"receipt-{r.Number}-{period}.pdf");
        }).RequireAuthorization().WithTags("Reports");

        // Реестр Excel по всем лицевым счетам за месяц: только сотрудник
        app.MapGet("/reports/register/{period}/xlsx", async (NpgsqlDataSource db, string period) =>
        {
            if (!TryParsePeriod(period, out var p))
                return Results.BadRequest(new { error = "Формат периода: гггг-мм, например 2026-10." });
            await using var c = await db.OpenConnectionAsync();
            var rows = (await c.QueryAsync<RegisterRow>(
                @"SELECT ac.number, b.code AS building_code, ac.area_m2, a.method, a.volume_gcal, a.amount,
                         COALESCE((SELECT sum(r.delta_amount) FROM recalculations r WHERE r.accrual_id = a.id), 0) AS recalc_delta
                  FROM accruals a
                  JOIN accounts ac ON ac.id = a.account_id
                  JOIN buildings b ON b.id = ac.building_id
                  WHERE a.period = @p ORDER BY ac.number", new { p })).ToList();
            if (rows.Count == 0) return Results.NotFound(new { error = "За этот период начислений нет." });
            return Results.File(RegisterExcel.Build(period, rows),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"register-{period}.xlsx");
        }).RequireAuthorization(pol => pol.RequireRole(Operator, Admin)).WithTags("Reports");
    }
}
