using System.Globalization;
using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HeatAccruals.Api;

// ---- Строки из БД для отчётов ----
public class ReceiptFull
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public string BuildingCode { get; set; } = "";
    public decimal AreaM2 { get; set; }
    public DateTime Period { get; set; }
    public string Method { get; set; } = "";
    public decimal VolumeGcal { get; set; }
    public decimal Amount { get; set; }
    public decimal PricePerGcal { get; set; }
}

public class RecalcLine
{
    public string Reason { get; set; } = "";
    public decimal DeltaAmount { get; set; }
}

public class RegisterRow
{
    public string Number { get; set; } = "";
    public string BuildingCode { get; set; } = "";
    public decimal AreaM2 { get; set; }
    public string Method { get; set; } = "";
    public decimal VolumeGcal { get; set; }
    public decimal Amount { get; set; }
    public decimal RecalcDelta { get; set; }
}

/// <summary>Форматирование чисел не зависит от региональных настроек сервера.</summary>
public static class Fmt
{
    private static readonly string[] Months =
    {
        "Январь", "Февраль", "Март", "Апрель", "Май", "Июнь",
        "Июль", "Август", "Сентябрь", "Октябрь", "Ноябрь", "Декабрь"
    };

    public static string Num(decimal v, int decimals = 2) =>
        Math.Round(v, decimals, MidpointRounding.AwayFromZero)
            .ToString("N" + decimals, CultureInfo.InvariantCulture)
            .Replace(",", " ").Replace(".", ",");

    public static string Money(decimal v, bool signed = false) =>
        (signed && v > 0 ? "+" : "") + Num(v) + " руб.";

    public static string PeriodTitle(DateTime p) => $"{Months[p.Month - 1]} {p.Year}";
    public static string MethodTitle(string m) => m == "meter" ? "По прибору учёта" : "По нормативу";
}

/// <summary>Квитанция в формате PDF.</summary>
public static class ReceiptPdf
{
    public static byte[] Generate(ReceiptFull r, List<RecalcLine> recalcs)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = true;
        var total = r.Amount + recalcs.Sum(x => x.DeltaAmount);

        return Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A5);
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontFamily("Arial").FontSize(11));

                page.Header().Column(col =>
                {
                    col.Item().Text("Квитанция за тепло").FontSize(18).Bold();
                    col.Item().Text($"Период: {Fmt.PeriodTitle(r.Period)}").FontColor(Colors.Grey.Darken2);
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(6);
                    Line(col, "Лицевой счёт", r.Number);
                    Line(col, "Дом", r.BuildingCode);
                    Line(col, "Площадь", $"{Fmt.Num(r.AreaM2)} м²");
                    Line(col, "Способ расчёта", Fmt.MethodTitle(r.Method));
                    Line(col, "Объём", $"{Fmt.Num(r.VolumeGcal, 3)} Гкал");
                    Line(col, "Тариф", $"{Fmt.Money(r.PricePerGcal)}/Гкал");
                    Line(col, "Начислено", Fmt.Money(r.Amount));
                    foreach (var x in recalcs)
                        Line(col, $"Перерасчёт: {x.Reason}", Fmt.Money(x.DeltaAmount, signed: true));
                    col.Item().LineHorizontal(1).LineColor(Colors.Grey.Medium);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Text("К оплате").Bold().FontSize(14);
                        row.ConstantItem(160).AlignRight().Text(Fmt.Money(total)).Bold().FontSize(14);
                    });
                });

                page.Footer().Text("Учебный проект. Все данные синтетические.")
                    .FontSize(8).FontColor(Colors.Grey.Medium);
            });
        }).GeneratePdf();
    }

    private static void Line(ColumnDescriptor col, string label, string value) =>
        col.Item().Row(row =>
        {
            row.RelativeItem().Text(label).FontColor(Colors.Grey.Darken2);
            row.ConstantItem(160).AlignRight().Text(value);
        });
}

/// <summary>Реестр начислений за месяц в формате Excel.</summary>
public static class RegisterExcel
{
    public static byte[] Build(string period, List<RegisterRow> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Реестр " + period);
        var headers = new[] { "Лицевой счёт", "Дом", "Площадь, м²", "Способ расчёта", "Объём, Гкал", "Начислено, руб.", "Перерасчёт, руб.", "Итого, руб." };
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        var row = 2;
        foreach (var r in rows)
        {
            ws.Cell(row, 1).Value = r.Number;
            ws.Cell(row, 2).Value = r.BuildingCode;
            ws.Cell(row, 3).Value = r.AreaM2;
            ws.Cell(row, 4).Value = Fmt.MethodTitle(r.Method);
            ws.Cell(row, 5).Value = r.VolumeGcal;
            ws.Cell(row, 6).Value = r.Amount;
            ws.Cell(row, 7).Value = r.RecalcDelta;
            ws.Cell(row, 8).Value = r.Amount + r.RecalcDelta;
            row++;
        }

        ws.Cell(row, 1).Value = "Итого";
        ws.Cell(row, 5).Value = rows.Sum(x => x.VolumeGcal);
        ws.Cell(row, 6).Value = rows.Sum(x => x.Amount);
        ws.Cell(row, 7).Value = rows.Sum(x => x.RecalcDelta);
        ws.Cell(row, 8).Value = rows.Sum(x => x.Amount + x.RecalcDelta);
        ws.Row(row).Style.Font.Bold = true;

        ws.Range(2, 3, row, 3).Style.NumberFormat.Format = "#,##0.00";
        ws.Range(2, 5, row, 5).Style.NumberFormat.Format = "#,##0.000";
        ws.Range(2, 6, row, 8).Style.NumberFormat.Format = "#,##0.00";
        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
