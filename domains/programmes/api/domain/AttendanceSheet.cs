using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using Tsr.Shared.Api;

namespace Tsr.Programmes.Api.Domain;

using SheetRows = SortedDictionary<int, Dictionary<int, string>>;

/// <summary>Reads the single worksheet issued by the report writer, including Excel's shared-string representation.</summary>
internal static class AttendanceSheet
{
    internal const int MaxUploadBytes = 4 * 1024 * 1024;
    private const int MaxPartBytes = 8 * 1024 * 1024;
    private const int MaxParts = 64;
    private const int MaxColumns = AttendanceWorkbook.MaxSessions + 3;
    private const int MaxRows = AttendanceWorkbook.HeaderRow + AttendanceWorkbook.MaxMembers;
    private static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Package = "http://schemas.openxmlformats.org/package/2006/relationships";

    internal static Result<SheetRows> Read(byte[] bytes)
    {
        if (bytes.Length > MaxUploadBytes)
            return Result.Fail<SheetRows>("The workbook exceeds 4 MiB.");
        try
        {
            using var input = new MemoryStream(bytes, writable: false);
            using var zip = new ZipArchive(input);
            if (zip.Entries.Count > MaxParts || zip.Entries.DistinctBy(e => e.FullName).Count() != zip.Entries.Count)
                return Result.Fail<SheetRows>("The workbook contains unexpected or duplicate parts.");

            var path = WorksheetPath(zip);
            var strings = zip.GetEntry("xl/sharedStrings.xml") is { } entry
                ? Root(entry, Sheet + "sst").Elements(Sheet + "si").Select(Text).ToArray()
                : [];
            var data = Root(Required(zip, path), Sheet + "worksheet").Element(Sheet + "sheetData");
            return Result.Ok(ReadRows(data ?? throw new InvalidDataException(), strings));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or XmlException or InvalidOperationException)
        {
            return Result.Fail<SheetRows>("Invalid attendance workbook. Use one worksheet, literal cell values and the original template layout.");
        }
    }

    private static string WorksheetPath(ZipArchive zip)
    {
        var workbook = Root(Required(zip, "xl/workbook.xml"), Sheet + "workbook");
        var sheet = workbook.Element(Sheet + "sheets")?.Elements(Sheet + "sheet").Single();
        var id = (string?)sheet?.Attribute(Rel + "id") ?? throw new InvalidDataException();
        var rels = Root(Required(zip, "xl/_rels/workbook.xml.rels"), Package + "Relationships");
        var relationship = rels.Elements(Package + "Relationship").Single(r => (string?)r.Attribute("Id") == id);
        if ((string?)relationship.Attribute("Type") != Rel.NamespaceName + "/worksheet" ||
            relationship.Attribute("TargetMode") is not null)
            throw new InvalidDataException();
        return (string?)relationship.Attribute("Target") switch
        {
            "worksheets/sheet1.xml" or "/xl/worksheets/sheet1.xml" => "xl/worksheets/sheet1.xml",
            _ => throw new InvalidDataException(),
        };
    }

    private static ZipArchiveEntry Required(ZipArchive zip, string path) => zip.GetEntry(path) ?? throw new InvalidDataException();

    private static XElement Root(ZipArchiveEntry entry, XName expected)
    {
        if (entry.Length > MaxPartBytes)
            throw new InvalidDataException();
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            MaxCharactersInDocument = MaxPartBytes,
            XmlResolver = null,
        });
        return XDocument.Load(reader).Root is { } root && root.Name == expected ? root : throw new InvalidDataException();
    }

    private static SheetRows ReadRows(XElement data, string[] strings)
    {
        var rows = new SheetRows();
        foreach (var row in data.Elements(Sheet + "row"))
        {
            int number = Positive((string?)row.Attribute("r"), MaxRows);
            var cells = new Dictionary<int, string>();
            if (!rows.TryAdd(number, cells))
                throw new InvalidDataException();
            var seen = new HashSet<int>();
            foreach (var cell in row.Elements(Sheet + "c"))
            {
                var column = Column((string?)cell.Attribute("r"), number);
                if (!seen.Add(column))
                    throw new InvalidDataException();
                var value = CellValue(cell, strings);
                if (!string.IsNullOrWhiteSpace(value))
                    cells.Add(column, value);
            }
        }
        return rows;
    }

    private static int Column(string? address, int row)
    {
        if (address is null || address.Length > 8)
            throw new InvalidDataException();
        var column = 0;
        var index = 0;
        while (index < address.Length && address[index] is >= 'A' and <= 'Z')
        {
            column = column * 26 + address[index++] - 'A' + 1;
            if (column > MaxColumns)
                throw new InvalidDataException();
        }
        if (column == 0 || Positive(address[index..], MaxRows) != row)
            throw new InvalidDataException();
        return column;
    }

    private static int Positive(string? text, int max) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 && n <= max
            ? n : throw new InvalidDataException();

    private static string CellValue(XElement cell, string[] strings)
    {
        if (cell.Element(Sheet + "f") is not null)
            throw new InvalidDataException();
        string? raw = (string?)cell.Element(Sheet + "v");
        return (string?)cell.Attribute("t") switch
        {
            "inlineStr" => Text(cell.Element(Sheet + "is") ?? throw new InvalidDataException()),
            "s" when int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var i)
                && i >= 0 && i < strings.Length => strings[i],
            "n" or null => raw ?? string.Empty,
            _ => throw new InvalidDataException(),
        };
    }

    private static string Text(XElement element) => (string?)element.Element(Sheet + "t") ??
        string.Concat(element.Elements(Sheet + "r").Select(run => (string?)run.Element(Sheet + "t")));
}
