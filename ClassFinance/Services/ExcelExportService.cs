using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Xml;
using Microsoft.Win32;

namespace ClassFinance.Services
{
    public sealed class ExcelExportSheet
    {
        public string Name { get; }
        public IReadOnlyList<string> Headers { get; }
        public IReadOnlyList<IReadOnlyList<object>> Rows { get; }

        public ExcelExportSheet(string name, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object>> rows)
        {
            Name = name;
            Headers = headers;
            Rows = rows.ToList();
        }
    }

    public static class ExcelExportService
    {
        private const string SpreadsheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private const string RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const string PackageRelationshipNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
        private const string ContentTypeNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";

        public static IReadOnlyList<object> Row(params object[] values) => values;

        public static string SaveWorkbook(Window owner, string suggestedFileName, IReadOnlyList<ExcelExportSheet> sheets)
        {
            if (sheets == null || sheets.Count == 0)
                throw new ArgumentException("Tambahkan setidaknya satu lembar data untuk diekspor.", nameof(sheets));

            var dialog = new SaveFileDialog
            {
                AddExtension = true,
                DefaultExt = ".xlsx",
                Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                FileName = suggestedFileName,
                OverwritePrompt = true
            };

            if (dialog.ShowDialog(owner) != true)
                return null;

            WriteWorkbook(dialog.FileName, sheets);
            return dialog.FileName;
        }

        private static void WriteWorkbook(string path, IReadOnlyList<ExcelExportSheet> sheets)
        {
            using var file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            using var archive = new ZipArchive(file, ZipArchiveMode.Create);

            WriteContentTypes(archive, sheets.Count);
            WriteRootRelationships(archive);
            WriteWorkbookXml(archive, sheets);
            WriteWorkbookRelationships(archive, sheets.Count);
            WriteStyles(archive);

            for (var index = 0; index < sheets.Count; index++)
                WriteWorksheet(archive, sheets[index], index + 1);
        }

        private static void WriteContentTypes(ZipArchive archive, int sheetCount) => WriteXml(archive, "[Content_Types].xml", writer =>
        {
            writer.WriteStartElement("Types", ContentTypeNamespace);
            writer.WriteStartElement("Default", ContentTypeNamespace);
            writer.WriteAttributeString("Extension", "rels");
            writer.WriteAttributeString("ContentType", "application/vnd.openxmlformats-package.relationships+xml");
            writer.WriteEndElement();
            writer.WriteStartElement("Default", ContentTypeNamespace);
            writer.WriteAttributeString("Extension", "xml");
            writer.WriteAttributeString("ContentType", "application/xml");
            writer.WriteEndElement();
            WriteContentOverride(writer, "/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
            WriteContentOverride(writer, "/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
            for (var index = 1; index <= sheetCount; index++)
                WriteContentOverride(writer, $"/xl/worksheets/sheet{index}.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
            writer.WriteEndElement();
        });

        private static void WriteContentOverride(XmlWriter writer, string partName, string contentType)
        {
            writer.WriteStartElement("Override", ContentTypeNamespace);
            writer.WriteAttributeString("PartName", partName);
            writer.WriteAttributeString("ContentType", contentType);
            writer.WriteEndElement();
        }

        private static void WriteRootRelationships(ZipArchive archive) => WriteXml(archive, "_rels/.rels", writer =>
        {
            writer.WriteStartElement("Relationships", PackageRelationshipNamespace);
            writer.WriteStartElement("Relationship", PackageRelationshipNamespace);
            writer.WriteAttributeString("Id", "rId1");
            writer.WriteAttributeString("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument");
            writer.WriteAttributeString("Target", "xl/workbook.xml");
            writer.WriteEndElement();
            writer.WriteEndElement();
        });

        private static void WriteWorkbookXml(ZipArchive archive, IReadOnlyList<ExcelExportSheet> sheets) =>
            WriteXml(archive, "xl/workbook.xml", writer =>
            {
                writer.WriteStartElement("workbook", SpreadsheetNamespace);
                writer.WriteAttributeString("xmlns", "r", null, RelationshipNamespace);
                writer.WriteStartElement("bookViews", SpreadsheetNamespace);
                writer.WriteStartElement("workbookView", SpreadsheetNamespace);
                writer.WriteAttributeString("activeTab", "0");
                writer.WriteEndElement();
                writer.WriteEndElement();
                writer.WriteStartElement("sheets", SpreadsheetNamespace);
                for (var index = 0; index < sheets.Count; index++)
                {
                    writer.WriteStartElement("sheet", SpreadsheetNamespace);
                    writer.WriteAttributeString("name", MakeSheetName(sheets[index].Name));
                    writer.WriteAttributeString("sheetId", (index + 1).ToString(CultureInfo.InvariantCulture));
                    writer.WriteAttributeString("r", "id", RelationshipNamespace, $"rId{index + 1}");
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
                writer.WriteEndElement();
            });

        private static void WriteWorkbookRelationships(ZipArchive archive, int sheetCount) =>
            WriteXml(archive, "xl/_rels/workbook.xml.rels", writer =>
            {
                writer.WriteStartElement("Relationships", PackageRelationshipNamespace);
                for (var index = 1; index <= sheetCount; index++)
                {
                    writer.WriteStartElement("Relationship", PackageRelationshipNamespace);
                    writer.WriteAttributeString("Id", $"rId{index}");
                    writer.WriteAttributeString("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet");
                    writer.WriteAttributeString("Target", $"worksheets/sheet{index}.xml");
                    writer.WriteEndElement();
                }
                writer.WriteStartElement("Relationship", PackageRelationshipNamespace);
                writer.WriteAttributeString("Id", $"rId{sheetCount + 1}");
                writer.WriteAttributeString("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles");
                writer.WriteAttributeString("Target", "styles.xml");
                writer.WriteEndElement();
                writer.WriteEndElement();
            });

        private static void WriteStyles(ZipArchive archive) => WriteXml(archive, "xl/styles.xml", writer =>
        {
            writer.WriteStartElement("styleSheet", SpreadsheetNamespace);
            writer.WriteStartElement("numFmts", SpreadsheetNamespace);
            writer.WriteAttributeString("count", "1");
            writer.WriteStartElement("numFmt", SpreadsheetNamespace);
            writer.WriteAttributeString("numFmtId", "164");
            writer.WriteAttributeString("formatCode", "\"Rp\" #,##0;[Red]-\"Rp\" #,##0");
            writer.WriteEndElement();
            writer.WriteEndElement();

            writer.WriteStartElement("fonts", SpreadsheetNamespace);
            writer.WriteAttributeString("count", "2");
            WriteFont(writer, bold: false, "FF20232B");
            WriteFont(writer, bold: true, "FFFFFFFF");
            writer.WriteEndElement();

            writer.WriteStartElement("fills", SpreadsheetNamespace);
            writer.WriteAttributeString("count", "3");
            WriteFill(writer, "none");
            WriteFill(writer, "gray125");
            WriteFill(writer, "solid", "FF242630");
            writer.WriteEndElement();

            writer.WriteStartElement("borders", SpreadsheetNamespace);
            writer.WriteAttributeString("count", "1");
            writer.WriteStartElement("border", SpreadsheetNamespace);
            foreach (var side in new[] { "left", "right", "top", "bottom", "diagonal" })
                writer.WriteElementString(side, SpreadsheetNamespace, string.Empty);
            writer.WriteEndElement();
            writer.WriteEndElement();

            writer.WriteStartElement("cellStyleXfs", SpreadsheetNamespace);
            writer.WriteAttributeString("count", "1");
            WriteCellFormat(writer, 0, 0, 0, false);
            writer.WriteEndElement();
            writer.WriteStartElement("cellXfs", SpreadsheetNamespace);
            writer.WriteAttributeString("count", "3");
            WriteCellFormat(writer, 0, 0, 0, false);
            WriteCellFormat(writer, 0, 1, 2, false);
            WriteCellFormat(writer, 164, 0, 0, true);
            writer.WriteEndElement();

            writer.WriteStartElement("cellStyles", SpreadsheetNamespace);
            writer.WriteAttributeString("count", "1");
            writer.WriteStartElement("cellStyle", SpreadsheetNamespace);
            writer.WriteAttributeString("name", "Normal");
            writer.WriteAttributeString("xfId", "0");
            writer.WriteAttributeString("builtinId", "0");
            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndElement();
        });

        private static void WriteFont(XmlWriter writer, bool bold, string color)
        {
            writer.WriteStartElement("font", SpreadsheetNamespace);
            if (bold) writer.WriteElementString("b", SpreadsheetNamespace, string.Empty);
            writer.WriteStartElement("sz", SpreadsheetNamespace);
            writer.WriteAttributeString("val", "11");
            writer.WriteEndElement();
            writer.WriteStartElement("color", SpreadsheetNamespace);
            writer.WriteAttributeString("rgb", color);
            writer.WriteEndElement();
            writer.WriteStartElement("name", SpreadsheetNamespace);
            writer.WriteAttributeString("val", "Calibri");
            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        private static void WriteFill(XmlWriter writer, string pattern, string foregroundColor = null)
        {
            writer.WriteStartElement("fill", SpreadsheetNamespace);
            writer.WriteStartElement("patternFill", SpreadsheetNamespace);
            writer.WriteAttributeString("patternType", pattern);
            if (foregroundColor != null)
            {
                writer.WriteStartElement("fgColor", SpreadsheetNamespace);
                writer.WriteAttributeString("rgb", foregroundColor);
                writer.WriteEndElement();
                writer.WriteStartElement("bgColor", SpreadsheetNamespace);
                writer.WriteAttributeString("indexed", "64");
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        private static void WriteCellFormat(XmlWriter writer, int numberFormatId, int fontId, int fillId, bool applyNumberFormat)
        {
            writer.WriteStartElement("xf", SpreadsheetNamespace);
            writer.WriteAttributeString("numFmtId", numberFormatId.ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("fontId", fontId.ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("fillId", fillId.ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("borderId", "0");
            writer.WriteAttributeString("xfId", "0");
            if (fontId != 0) writer.WriteAttributeString("applyFont", "1");
            if (fillId != 0) writer.WriteAttributeString("applyFill", "1");
            if (applyNumberFormat) writer.WriteAttributeString("applyNumberFormat", "1");
            writer.WriteEndElement();
        }

        private static void WriteWorksheet(ZipArchive archive, ExcelExportSheet sheet, int sheetNumber) =>
            WriteXml(archive, $"xl/worksheets/sheet{sheetNumber}.xml", writer =>
            {
                var columnCount = Math.Max(1, sheet.Headers.Count);
                var finalRow = Math.Max(1, sheet.Rows.Count + 1);
                var lastCell = $"{ColumnName(columnCount)}{finalRow}";

                writer.WriteStartElement("worksheet", SpreadsheetNamespace);
                writer.WriteStartElement("dimension", SpreadsheetNamespace);
                writer.WriteAttributeString("ref", $"A1:{lastCell}");
                writer.WriteEndElement();
                writer.WriteStartElement("sheetViews", SpreadsheetNamespace);
                writer.WriteStartElement("sheetView", SpreadsheetNamespace);
                writer.WriteAttributeString("workbookViewId", "0");
                writer.WriteStartElement("pane", SpreadsheetNamespace);
                writer.WriteAttributeString("ySplit", "1");
                writer.WriteAttributeString("topLeftCell", "A2");
                writer.WriteAttributeString("activePane", "bottomLeft");
                writer.WriteAttributeString("state", "frozen");
                writer.WriteEndElement();
                writer.WriteStartElement("selection", SpreadsheetNamespace);
                writer.WriteAttributeString("pane", "bottomLeft");
                writer.WriteAttributeString("activeCell", "A2");
                writer.WriteAttributeString("sqref", "A2");
                writer.WriteEndElement();
                writer.WriteEndElement();
                writer.WriteEndElement();

                writer.WriteStartElement("sheetFormatPr", SpreadsheetNamespace);
                writer.WriteAttributeString("defaultRowHeight", "19");
                writer.WriteEndElement();
                writer.WriteStartElement("cols", SpreadsheetNamespace);
                for (var column = 1; column <= columnCount; column++)
                {
                    writer.WriteStartElement("col", SpreadsheetNamespace);
                    writer.WriteAttributeString("min", column.ToString(CultureInfo.InvariantCulture));
                    writer.WriteAttributeString("max", column.ToString(CultureInfo.InvariantCulture));
                    writer.WriteAttributeString("width", "22");
                    writer.WriteAttributeString("customWidth", "1");
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();

                writer.WriteStartElement("sheetData", SpreadsheetNamespace);
                writer.WriteStartElement("row", SpreadsheetNamespace);
                writer.WriteAttributeString("r", "1");
                writer.WriteAttributeString("ht", "24");
                writer.WriteAttributeString("customHeight", "1");
                for (var column = 0; column < sheet.Headers.Count; column++)
                    WriteCell(writer, $"{ColumnName(column + 1)}1", sheet.Headers[column], 1);
                writer.WriteEndElement();

                for (var rowIndex = 0; rowIndex < sheet.Rows.Count; rowIndex++)
                {
                    var rowNumber = rowIndex + 2;
                    writer.WriteStartElement("row", SpreadsheetNamespace);
                    writer.WriteAttributeString("r", rowNumber.ToString(CultureInfo.InvariantCulture));
                    for (var column = 0; column < sheet.Headers.Count; column++)
                    {
                        var value = column < sheet.Rows[rowIndex].Count ? sheet.Rows[rowIndex][column] : null;
                        WriteCell(writer, $"{ColumnName(column + 1)}{rowNumber}", value, null);
                    }
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();

                writer.WriteStartElement("autoFilter", SpreadsheetNamespace);
                writer.WriteAttributeString("ref", $"A1:{lastCell}");
                writer.WriteEndElement();
                writer.WriteStartElement("pageMargins", SpreadsheetNamespace);
                writer.WriteAttributeString("left", "0.25");
                writer.WriteAttributeString("right", "0.25");
                writer.WriteAttributeString("top", "0.5");
                writer.WriteAttributeString("bottom", "0.5");
                writer.WriteAttributeString("header", "0.2");
                writer.WriteAttributeString("footer", "0.2");
                writer.WriteEndElement();
                writer.WriteEndElement();
            });

        private static void WriteCell(XmlWriter writer, string reference, object value, int? explicitStyle)
        {
            var style = explicitStyle ?? (value is decimal or double or float ? 2 : (int?)null);
            writer.WriteStartElement("c", SpreadsheetNamespace);
            writer.WriteAttributeString("r", reference);
            if (style.HasValue)
                writer.WriteAttributeString("s", style.Value.ToString(CultureInfo.InvariantCulture));

            if (value == null)
            {
                writer.WriteEndElement();
                return;
            }

            if (value is bool boolean)
            {
                writer.WriteAttributeString("t", "b");
                writer.WriteElementString("v", SpreadsheetNamespace, boolean ? "1" : "0");
            }
            else if (IsNumber(value))
            {
                writer.WriteAttributeString("t", "n");
                writer.WriteElementString("v", SpreadsheetNamespace, Convert.ToString(value, CultureInfo.InvariantCulture));
            }
            else
            {
                writer.WriteAttributeString("t", "inlineStr");
                writer.WriteStartElement("is", SpreadsheetNamespace);
                writer.WriteStartElement("t", SpreadsheetNamespace);
                writer.WriteAttributeString("xml", "space", "http://www.w3.org/XML/1998/namespace", "preserve");
                var text = value is DateTime date
                    ? date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                    : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
                writer.WriteString(new string(text.Where(XmlConvert.IsXmlChar).ToArray()));
                writer.WriteEndElement();
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        private static bool IsNumber(object value) =>
            value is byte or sbyte or short or ushort or int or uint or long or ulong or decimal or double or float;

        private static string ColumnName(int column)
        {
            var name = string.Empty;
            while (column > 0)
            {
                column--;
                name = (char)('A' + column % 26) + name;
                column /= 26;
            }
            return name;
        }

        private static string MakeSheetName(string name)
        {
            var sanitized = string.IsNullOrWhiteSpace(name) ? "Data" : name;
            foreach (var character in new[] { '\\', '/', '?', '*', '[', ']', ':' })
                sanitized = sanitized.Replace(character, '_');
            return sanitized.Length <= 31 ? sanitized : sanitized[..31];
        }

        private static void WriteXml(ZipArchive archive, string entryName, Action<XmlWriter> write)
        {
            var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
            using var stream = entry.Open();
            using var writer = XmlWriter.Create(stream, new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                OmitXmlDeclaration = false,
                Indent = false,
                CloseOutput = false
            });
            writer.WriteStartDocument();
            write(writer);
            writer.WriteEndDocument();
        }
    }
}
