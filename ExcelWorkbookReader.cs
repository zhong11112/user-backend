using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ExcelDataReader;

namespace UserDirectory.Excel;

internal sealed record ExcelWorkbookOverview(ExcelWorkbookData Data, bool Limited);
internal sealed record ExcelWorkbookData(int SheetCount, List<ExcelSheetData> Sheets, bool ScanLimited);
internal sealed record ExcelSheetData(string Name, int RowsRead, int NonEmptyRows, int ColumnsRead,
    List<ExcelSampleRow> SampleRows, List<ExcelColumnData> Columns);
internal sealed record ExcelSampleRow(int Row, object?[] Values);
internal sealed record ExcelColumnData(int Column, int Missing, int NumericCount,
    double? Min, int? MinRow, double? Max, int? MaxRow, double? Sum);
internal sealed class WorkbookTooLargeException : Exception;

internal static class ExcelWorkbookReader
{
    private const int MaxSheets = 6;
    private const int MaxRows = 5000;
    private const int MaxColumns = 16;
    private const int MaxSampleRows = 12;
    private const int MaxSampleBytes = 1100;
    private const int MaxCellChars = 48;
    private const long MaxExpandedBytes = 64 * 1024 * 1024;

    internal static readonly JsonSerializerOptions DataJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    static ExcelWorkbookReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static ExcelWorkbookOverview Read(Stream stream, string extension, CancellationToken ct)
    {
        if (extension == ".xlsx")
        {
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
            {
                long expandedBytes = 0;
                foreach (var entry in archive.Entries)
                {
                    if (entry.Length > MaxExpandedBytes - expandedBytes)
                        throw new WorkbookTooLargeException();
                    expandedBytes += entry.Length;
                }
            }
            stream.Position = 0;
        }

        var configuration = new ExcelReaderConfiguration { SinglePassMode = true };
        using var reader = extension == ".xlsx"
            ? ExcelReaderFactory.CreateOpenXmlReader(stream, configuration)
            : ExcelReaderFactory.CreateBinaryReader(stream, configuration);

        var sheetCount = reader.ResultsCount;
        var scanLimited = sheetCount > MaxSheets;
        var sampleLimited = false;
        var sheets = new List<ExcelSheetData>();
        for (var i = 0; i < Math.Min(sheetCount, MaxSheets); i++)
        {
            sheets.Add(ReadSheet(reader, ref scanLimited, ref sampleLimited, ct));
            if (i + 1 == MaxSheets || !reader.NextResult())
                break;
        }

        return new(new(sheetCount, sheets, scanLimited), scanLimited || sampleLimited);
    }

    private static ExcelSheetData ReadSheet(IExcelDataReader reader, ref bool scanLimited, ref bool sampleLimited,
        CancellationToken ct)
    {
        var name = reader.Name;
        var columnStats = new ColumnStats[MaxColumns];
        var samples = new List<ExcelSampleRow>();
        var rowsRead = 0;
        var columnsRead = 0;
        var nonEmptyRows = 0;
        var sampleBytes = 0;

        while (reader.Read())
        {
            ct.ThrowIfCancellationRequested();
            if (rowsRead == MaxRows)
            {
                scanLimited = true;
                break;
            }
            rowsRead++;
            scanLimited |= reader.FieldCount > MaxColumns;
            var columnCount = Math.Min(reader.FieldCount, MaxColumns);
            columnsRead = Math.Max(columnsRead, columnCount);
            var values = samples.Count < MaxSampleRows && sampleBytes < MaxSampleBytes
                ? new object?[columnCount]
                : null;
            var hasData = false;

            for (var column = 0; column < columnCount; column++)
            {
                var value = reader.GetValue(column);
                if (value is null || value is string text && string.IsNullOrWhiteSpace(text))
                    continue;

                hasData = true;
                columnStats[column].Add(value, rowsRead);
                if (values is not null)
                    values[column] = SampleValue(value, ref sampleLimited);
            }

            if (!hasData)
                continue;
            nonEmptyRows++;
            if (values is null)
                continue;

            var sample = new ExcelSampleRow(rowsRead, values);
            var size = JsonSerializer.SerializeToUtf8Bytes(sample, DataJson).Length;
            if (samples.Count == 0 || sampleBytes + size <= MaxSampleBytes)
            {
                samples.Add(sample);
                sampleBytes += size;
            }
            else
            {
                sampleBytes = MaxSampleBytes;
            }
        }

        sampleLimited |= samples.Count < nonEmptyRows;
        var columns = new List<ExcelColumnData>();
        for (var i = 0; i < columnsRead; i++)
            columns.Add(columnStats[i].Summarize(i + 1, nonEmptyRows));

        return new(name, rowsRead, nonEmptyRows, columnsRead, samples, columns);
    }

    private static object? SampleValue(object value, ref bool limited)
    {
        if (value is string { Length: > MaxCellChars } text)
        {
            limited = true;
            var length = char.IsHighSurrogate(text[MaxCellChars - 1]) ? MaxCellChars - 1 : MaxCellChars;
            return text[..length] + "…";
        }
        return value is double number && !double.IsFinite(number) ? null : value;
    }

    private struct ColumnStats
    {
        private int count;
        private int numericCount;
        private double min;
        private double max;
        private int minRow;
        private int maxRow;
        private double sum;

        public void Add(object value, int row)
        {
            count++;
            var number = value switch { double d => d, int i => i, _ => double.NaN };
            if (!double.IsFinite(number))
                return;

            if (numericCount == 0 || number < min)
            {
                min = number;
                minRow = row;
            }
            if (numericCount == 0 || number > max)
            {
                max = number;
                maxRow = row;
            }
            sum += number;
            numericCount++;
        }

        public readonly ExcelColumnData Summarize(int column, int rowCount) => new(column, rowCount - count,
            numericCount, numericCount == 0 ? null : min, numericCount == 0 ? null : minRow,
            numericCount == 0 ? null : max, numericCount == 0 ? null : maxRow,
            numericCount > 0 && double.IsFinite(sum) ? sum : null);
    }
}
