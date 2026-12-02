using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;

namespace List2DiGiCo
{
    /// <summary>One-sheet Excel workbook with no Excel needed: a bold, frozen header row with a filter, column widths from the text,
    /// numbers stored as numbers and everything else as text (so "=Sub" or "-Vox" never runs as a formula).</summary>
    public static class XlsxWriter
    {
        public static void Write(string path, string sheet, IList<string[]> rows, ICollection<int> numberColumns)
        {
            int cols = rows.Count == 0 ? 1 : Math.Max(1, rows.Max(r => r.Length));
            var x = new StringBuilder();
            x.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            x.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            x.Append("<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
            x.Append("<cols>");
            for (int c = 0; c < cols; c++)
            {
                int w = rows.Select(r => c < r.Length && r[c] != null ? r[c].Length : 0).DefaultIfEmpty(0).Max();
                x.Append("<col min=\"" + (c + 1) + "\" max=\"" + (c + 1) + "\" width=\"" + Math.Min(60, Math.Max(8, w + 2)) + "\" customWidth=\"1\"/>");
            }
            x.Append("</cols><sheetData>");
            for (int r = 0; r < rows.Count; r++)
            {
                x.Append("<row r=\"" + (r + 1) + "\">");
                for (int c = 0; c < rows[r].Length; c++)
                {
                    var v = (rows[r][c] ?? "").Replace("\r", " ").Replace("\n", " ");
                    if (v.Length == 0) continue;
                    string at = Col(c) + (r + 1), style = r == 0 ? " s=\"1\"" : "";
                    double num;
                    if (r > 0 && numberColumns != null && numberColumns.Contains(c) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out num))
                        x.Append("<c r=\"" + at + "\"" + style + "><v>" + num.ToString("R", CultureInfo.InvariantCulture) + "</v></c>");
                    else
                        x.Append("<c r=\"" + at + "\"" + style + " t=\"inlineStr\"><is><t xml:space=\"preserve\">" + Xml(v) + "</t></is></c>");
                }
                x.Append("</row>");
            }
            x.Append("</sheetData>");
            if (rows.Count > 0) x.Append("<autoFilter ref=\"A1:" + Col(cols - 1) + rows.Count + "\"/>");
            x.Append("</worksheet>");

            var tmp = path + ".tmp";
            try { WriteZip(tmp, sheet, rows, cols, x.ToString()); }
            catch { try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { } throw; }
            // write to a temporary file first: a failed export must not leave half a workbook where the last good one was
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        static void WriteZip(string tmp, string sheet, IList<string[]> rows, int cols, string sheetXml)
        {
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                Put(zip, "[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                    "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                    "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                    "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
                    "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
                Put(zip, "_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
                Put(zip, "xl/workbook.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
                    "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"" + Xml(SheetName(sheet)) + "\" sheetId=\"1\" r:id=\"rId1\"/></sheets>" +
                    (rows.Count > 0 ? "<definedNames><definedName name=\"_xlnm._FilterDatabase\" localSheetId=\"0\" hidden=\"1\">'" + Xml(SheetName(sheet).Replace("'", "''")) + "'!$A$1:$" + Col(cols - 1) + "$" + rows.Count + "</definedName></definedNames>" : "") +
                    "</workbook>");
                Put(zip, "xl/_rels/workbook.xml.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
                    "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");
                Put(zip, "xl/styles.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                    "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>" +
                    "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>" +
                    "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
                    "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
                    "<cellXfs count=\"2\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/><xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/></cellXfs>" +
                    "</styleSheet>");
                Put(zip, "xl/worksheets/sheet1.xml", sheetXml);
            }
        }

        static void Put(ZipArchive zip, string name, string text)
        {
            var e = zip.CreateEntry(name, CompressionLevel.Optimal);
            using (var w = new StreamWriter(e.Open(), new UTF8Encoding(false))) w.Write(text);
        }

        /// <summary>Column letters: 0 A, 25 Z, 26 AA.</summary>
        static string Col(int c)
        {
            var s = "";
            for (c++; c > 0; c = (c - 1) / 26) s = (char)('A' + (c - 1) % 26) + s;
            return s;
        }

        /// <summary>Excel refuses a sheet name over 31 characters or holding : \ / ? * [ ].</summary>
        static string SheetName(string s)
        {
            var t = new string((s ?? "").Where(ch => ":\\/?*[]".IndexOf(ch) < 0 && !char.IsControl(ch)).ToArray()).Trim().Trim('\'');
            if (t.Length == 0) t = "Sheet1";
            return t.Length > 31 ? t.Substring(0, 31) : t;
        }

        /// <summary>Text for XML, without characters XML 1.0 can't hold (a control character from a PDF would make Excel refuse the file).</summary>
        static string Xml(string s)
        {
            var clean = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (char.IsHighSurrogate(ch) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { clean.Append(ch).Append(s[++i]); continue; }
                if (char.IsSurrogate(ch) || ch < 0x20 && ch != '\t' || ch == 0xFFFE || ch == 0xFFFF) continue;
                clean.Append(ch);
            }
            return SecurityElement.Escape(clean.ToString());
        }
    }
}
