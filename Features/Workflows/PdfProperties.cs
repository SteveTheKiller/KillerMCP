using System.Globalization;
using System.Text;

namespace KillerMCP;

/// <summary>
/// Sets the title, author, subject and keywords of a PDF that was just made, names the program that made it, and
/// counts its pages. Microsoft Edge and KillerPDF both write a plain list of objects with a table of where each one
/// starts, so the one object with the properties is replaced and the table is written anew. Nothing of the old
/// properties stays in the file.
/// </summary>
internal sealed record PdfProperties(string? Title = null, string? Author = null, string? Subject = null, string? Keywords = null)
{
    /// <summary>The program a PDF names when KillerPDF had no part in it. A browser that drew the page is never named.</summary>
    public static readonly string OwnMaker = "KillerMCP " + (typeof(PdfProperties).Assembly.GetName().Version ?? new Version(0, 0, 0)).ToString(3);
    // How the name starts in a PDF: as plain text, or as UTF-16, which is how KillerPDF writes it.
    private static readonly string[] KillerPdf = ["(KillerPDF", "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes("KillerPDF"))];
    private const long MaximumBytes = 512L * 1024 * 1024;

    /// <summary>
    /// Writes the properties into the PDF and returns its page count. Null when the file is not built the way
    /// both makers build one, and then it is left as it was.
    /// </summary>
    public int? Write(string path, string maker) => Apply(path, this, maker);

    /// <summary>The same for a PDF whose page already had the right title, which is kept.</summary>
    public static int? KeepTitle(string path, string maker) => Apply(path, null, maker);

    private static int? Apply(string path, PdfProperties? values, string maker)
    {
        try
        {
            if (new FileInfo(path).Length > MaximumBytes) return null;
            var file = new Reader(File.ReadAllBytes(path));
            var pages = file.Pages();
            File.WriteAllBytes(path, file.With(values, maker));
            return pages;
        }
        catch (Exception exception) when (exception is InvalidDataException or IndexOutOfRangeException or ArgumentOutOfRangeException or FormatException or OverflowException) { return null; }
    }

    private static string Text(string value)
    {
        if (value.All(letter => letter is >= ' ' and <= '~')) return "(" + value.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)") + ")";
        return "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(value)) + ">";
    }

    private sealed class Reader
    {
        private readonly byte[] data;
        private readonly SortedDictionary<int, (long Offset, int Generation, char Kind)> table = [];
        private readonly int tableStart, root;
        private readonly int? info;
        private readonly List<(string Key, string Value)> trailer;

        public Reader(byte[] bytes)
        {
            data = bytes;
            var tail = Encoding.Latin1.GetString(data, Math.Max(0, data.Length - 1024), Math.Min(1024, data.Length));
            var mark = tail.LastIndexOf("startxref", StringComparison.Ordinal);
            if (mark < 0) throw new InvalidDataException();
            var position = Math.Max(0, data.Length - 1024) + mark + 9;
            tableStart = Number(ref position);
            position = tableStart;
            Expect(ref position, "xref");
            while (Skip(ref position) is >= (byte)'0' and <= (byte)'9')
            {
                var first = Number(ref position);
                var count = Number(ref position);
                for (var index = 0; index < count; index++)
                {
                    long offset = Number(ref position);
                    var generation = Number(ref position);
                    table[first + index] = (offset, generation, (char)Skip(ref position));
                    position++;
                }
            }
            Expect(ref position, "trailer");
            trailer = Dictionary(ref position);
            // An earlier part of the file, or an encrypted one, is not something either maker writes here.
            if (trailer.Any(item => item.Key is "Prev" or "XRefStm" or "Encrypt")) throw new InvalidDataException();
            root = Reference(Value(trailer, "Root"));
            info = trailer.Any(item => item.Key == "Info") ? Reference(Value(trailer, "Info")) : null;
        }

        public int Pages() => int.Parse(Value(Object(Reference(Value(Object(root, out _, out _), "Pages")), out _, out _), "Count"), NumberStyles.None, CultureInfo.InvariantCulture);

        public byte[] With(PdfProperties? values, string maker)
        {
            int start = tableStart, end = tableStart;
            var number = info ?? table.Keys.Max() + 1;
            List<(string Key, string Value)> old = info is null ? [] : Object(number, out start, out end);
            string? Old(string key) => old.FirstOrDefault(item => item.Key == key).Value;
            // A KillerPDF that names itself with its version knows it best.
            string Made(string key) => Old(key) is { } own && KillerPdf.Any(name => own.StartsWith(name, StringComparison.OrdinalIgnoreCase)) ? own : Text(maker);
            var now = "(D:" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "+00'00')";
            // A page without a title gets the name of its temporary file from Edge.
            var kept = Old("Title") is { } title && title != "(report.html)" ? title : null;
            var properties = new (string Key, string? Value)[]
            {
                ("Title", values is null ? kept : values.Title is { } own ? Text(own) : null),
                ("Author", values?.Author is { } author ? Text(author) : null),
                ("Subject", values?.Subject is { } subject ? Text(subject) : null),
                ("Keywords", values?.Keywords is { } keywords ? Text(keywords) : null),
                ("Creator", Made("Creator")), ("Producer", Made("Producer")),
                ("CreationDate", Old("CreationDate") ?? now), ("ModDate", Old("ModDate") ?? now),
            };
            var written = $"{number} 0 obj\n<<" + string.Join("\n", properties.Where(item => item.Value is not null).Select(item => $"/{item.Key} {item.Value}")) + ">>\nendobj\n";
            var added = Encoding.Latin1.GetBytes(written);
            var change = added.Length - (end - start);
            table[number] = (start, 0, 'n');

            var text = new StringBuilder("xref\n");
            var numbers = table.Keys.ToArray();
            for (var index = 0; index < numbers.Length;)
            {
                var last = index;
                while (last + 1 < numbers.Length && numbers[last + 1] == numbers[last] + 1) last++;
                text.Append(numbers[index]).Append(' ').Append(last - index + 1).Append('\n');
                for (; index <= last; index++)
                {
                    var (offset, generation, kind) = table[numbers[index]];
                    if (kind == 'n' && offset > start) offset += change;
                    text.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(' ').Append(generation.ToString("D5", CultureInfo.InvariantCulture)).Append(' ').Append(kind).Append(" \n");
                }
            }
            text.Append("trailer\n<<").Append(string.Join("\n", trailer.Where(item => item.Key is not ("Info" or "Size")).Select(item => $"/{item.Key} {item.Value}")))
                .Append("\n/Size ").Append(numbers[^1] + 1).Append("\n/Info ").Append(number).Append(" 0 R>>\nstartxref\n").Append(tableStart + change).Append("\n%%EOF\n");
            return [.. data.AsSpan(0, start), .. added, .. data.AsSpan(end, tableStart - end), .. Encoding.Latin1.GetBytes(text.ToString())];
        }

        private List<(string Key, string Value)> Object(int number, out int start, out int end)
        {
            if (!table.TryGetValue(number, out var entry) || entry.Kind != 'n') throw new InvalidDataException();
            start = checked((int)entry.Offset);
            var position = start;
            if (Number(ref position) != number) throw new InvalidDataException();
            _ = Number(ref position);
            Expect(ref position, "obj");
            var dictionary = Dictionary(ref position);
            Expect(ref position, "endobj");
            while (position < tableStart && IsSpace(data[position])) position++;
            end = position;
            return dictionary;
        }

        private static string Value(List<(string Key, string Value)> dictionary, string key) =>
            dictionary.FirstOrDefault(item => item.Key == key).Value ?? throw new InvalidDataException();

        private static int Reference(string value) =>
            value.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var number, "0", "R"] ? int.Parse(number, NumberStyles.None, CultureInfo.InvariantCulture) : throw new InvalidDataException();

        private List<(string Key, string Value)> Dictionary(ref int position)
        {
            Expect(ref position, "<<");
            var items = new List<(string, string)>();
            while (Skip(ref position) == '/')
            {
                var from = ++position;
                while (!IsSpace(data[position]) && !IsDelimiter(data[position])) position++;
                var key = Encoding.Latin1.GetString(data, from, position - from);
                Skip(ref position);
                from = position;
                PassValue(ref position, 0);
                // A reference is three words, and only the last says that it is one.
                var next = position;
                if (data[from] is >= (byte)'0' and <= (byte)'9' && Skip(ref next) is >= (byte)'0' and <= (byte)'9')
                {
                    _ = Number(ref next);
                    Expect(ref next, "R");
                    position = next;
                }
                items.Add((key, Encoding.Latin1.GetString(data, from, position - from)));
            }
            Expect(ref position, ">>");
            return items;
        }

        private void PassValue(ref int position, int depth)
        {
            if (depth > 50) throw new InvalidDataException();
            var first = Skip(ref position);
            if (first == '(')
            {
                for (var open = 0; ; position++)
                {
                    if (data[position] == '\\') position++;
                    else if (data[position] == '(') open++;
                    else if (data[position] == ')' && --open == 0) { position++; return; }
                }
            }
            if (first == '[' || first == '<' && data[position + 1] == '<')
            {
                var end = first == '[' ? "]" : ">>";
                position += end.Length;
                while (Skip(ref position) != end[0]) PassValue(ref position, depth + 1);
                Expect(ref position, end);
                return;
            }
            if (first == '<') { while (data[position] != '>') position++; position++; return; }
            var start = position;
            if (first == '/') position++;
            while (!IsSpace(data[position]) && !IsDelimiter(data[position])) position++;
            if (position == start) throw new InvalidDataException();
        }

        private byte Skip(ref int position) { while (IsSpace(data[position])) position++; return data[position]; }

        private int Number(ref int position)
        {
            Skip(ref position);
            var from = position;
            while (data[position] is >= (byte)'0' and <= (byte)'9') position++;
            return int.Parse(data.AsSpan(from, position - from), NumberStyles.None, CultureInfo.InvariantCulture);
        }

        private void Expect(ref int position, string word)
        {
            Skip(ref position);
            foreach (var letter in word) if (data[position++] != letter) throw new InvalidDataException();
        }

        private static bool IsSpace(byte value) => value is 0 or 9 or 10 or 12 or 13 or 32;
        private static bool IsDelimiter(byte value) => value is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'/' or (byte)'%';
    }
}
