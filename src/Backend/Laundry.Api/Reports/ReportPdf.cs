using Laundry.Api.Contracts;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Laundry.Api.Reports;

/// <summary>Renders any report as a printable PDF (landscape when it has many columns).</summary>
public static class ReportPdf
{
    public static byte[] Render(ReportDto report)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var wide = report.Columns.Count > 5;

        return Document.Create(container => container.Page(page =>
        {
            page.Size(wide ? PageSizes.A4.Landscape() : PageSizes.A4);
            page.Margin(28);
            page.DefaultTextStyle(x => x.FontSize(wide ? 8.5f : 9.5f));

            page.Header().Column(col =>
            {
                col.Item().Text(report.BusinessName).FontSize(15).Bold();
                col.Item().Text(report.Title).FontSize(12).SemiBold();
                col.Item().Text($"{report.Period}  ·  generated {ReportPeriod.LocalTime(report.GeneratedAtUtc)}").FontColor(Colors.Grey.Darken1);
            });

            page.Content().PaddingVertical(10).Column(col =>
            {
                col.Spacing(10);
                if (report.Summary.Count > 0)
                {
                    col.Item().Background(Colors.Grey.Lighten4).Padding(8).Column(s =>
                    {
                        foreach (var item in report.Summary)
                            s.Item().Row(r =>
                            {
                                r.RelativeItem().Text(item.Label);
                                r.AutoItem().Text(item.Value).Bold();
                            });
                    });
                }

                if (report.Rows.Count == 0)
                {
                    col.Item().Text("No records for this period.").Italic();
                    return;
                }

                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        foreach (var column in report.Columns)
                            c.RelativeColumn(column.IsNumeric ? 2 : 3);
                    });
                    table.Header(h =>
                    {
                        foreach (var column in report.Columns)
                        {
                            var cell = h.Cell().BorderBottom(1).BorderColor(Colors.Grey.Medium).PaddingVertical(3);
                            (column.IsNumeric ? cell.AlignRight() : cell).Text(column.Name).Bold();
                        }
                    });
                    foreach (var row in report.Rows)
                    {
                        for (var i = 0; i < report.Columns.Count; i++)
                        {
                            var cell = table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(2);
                            var text = i < row.Count ? row[i] : "";
                            (report.Columns[i].IsNumeric ? cell.AlignRight() : cell).Text(text);
                        }
                    }
                });
            });

            page.Footer().AlignCenter().Text(t => { t.Span("Page "); t.CurrentPageNumber(); t.Span(" of "); t.TotalPages(); });
        })).GeneratePdf();
    }
}
