using System.Collections.Generic;
using System.Text;

namespace ThirtyNights
{
    /// <summary>读取带引号、逗号和换行的 CSV。第一行是表头。</summary>
    public static class Csv
    {
        public static List<Dictionary<string, string>> Parse(string text)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                        else quoted = false;
                    }
                    else cell.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
                else if (c == '\n' || c == '\r')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    row.Add(cell.ToString()); cell.Clear();
                    rows.Add(row); row = new List<string>();
                }
                else cell.Append(c);
            }
            if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row); }

            var result = new List<Dictionary<string, string>>();
            if (rows.Count == 0) return result;
            var header = rows[0];
            for (int r = 1; r < rows.Count; r++)
            {
                if (rows[r].Count == 1 && string.IsNullOrWhiteSpace(rows[r][0])) continue;
                var d = new Dictionary<string, string>();
                for (int k = 0; k < header.Count; k++)
                    d[header[k].Trim()] = k < rows[r].Count ? rows[r][k].Trim() : "";
                result.Add(d);
            }
            return result;
        }

        public static string Get(this Dictionary<string, string> d, string key)
            => d.TryGetValue(key, out var v) ? v : "";
    }
}
