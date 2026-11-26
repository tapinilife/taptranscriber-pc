using System.IO.Compression;
using System.Security;

namespace TapTranscriberPC;

/// <summary>Cosa mettere nel file esportato.</summary>
sealed class SceltaEsportazione
{
    public bool Riassunto { get; set; } = true;
    public bool Attivita { get; set; } = true;
    public string? Riscritto { get; set; }   // stile da includere, se c'è
    public bool Trascrizione { get; set; } = true;
}

/// <summary>Esporta in Word (.docx, senza bisogno di Word), testo, Markdown e sottotitoli.</summary>
static class Esportatore
{
    public const string Filtro =
        "Word (*.docx)|*.docx|Testo (*.txt)|*.txt|Markdown (*.md)|*.md|Sottotitoli (*.srt)|*.srt";

    public static void Esporta(Voce v, string percorso, SceltaEsportazione s)
    {
        switch (Path.GetExtension(percorso).ToLowerInvariant())
        {
            case ".docx": Docx(v, percorso, s); break;
            case ".md": File.WriteAllText(percorso, Markdown(v, s), new UTF8Encoding(false)); break;
            case ".srt": File.WriteAllText(percorso, Srt(v), new UTF8Encoding(false)); break;
            default: File.WriteAllText(percorso, Testo(v, s), new UTF8Encoding(true)); break;
        }
    }

    static string Intestazione(Voce v) =>
        $"{v.Data.ToString("d MMMM yyyy, HH:mm", Tempo.Cultura)} · {Tempo.Durata(v.Durata)}";

    public static string Testo(Voce v, SceltaEsportazione s)
    {
        var sb = new StringBuilder();
        sb.AppendLine(v.Nome).AppendLine(Intestazione(v)).AppendLine();
        if (s.Riassunto && v.Riassunto != null) sb.AppendLine("RIASSUNTO").AppendLine(v.Riassunto).AppendLine();
        if (s.Attivita && v.Attivita is { Count: > 0 })
        {
            sb.AppendLine("COSE DA FARE");
            foreach (var a in v.Attivita) sb.AppendLine("• " + RigaAttivita(a));
            sb.AppendLine();
        }
        if (s.Riscritto != null && v.Riscritti.TryGetValue(s.Riscritto, out var r))
            sb.AppendLine(s.Riscritto.ToUpperInvariant()).AppendLine(r).AppendLine();
        if (s.Trascrizione)
        {
            sb.AppendLine("TRASCRIZIONE");
            foreach (var p in v.Parti) sb.AppendLine($"[{Tempo.Orario(p.Inizio)}]").AppendLine(p.Testo).AppendLine();
        }
        return sb.ToString();
    }

    static string Markdown(Voce v, SceltaEsportazione s)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# " + v.Nome).AppendLine().AppendLine("_" + Intestazione(v) + "_").AppendLine();
        if (s.Riassunto && v.Riassunto != null) sb.AppendLine("## Riassunto").AppendLine().AppendLine(v.Riassunto.Replace("• ", "- ")).AppendLine();
        if (s.Attivita && v.Attivita is { Count: > 0 })
        {
            sb.AppendLine("## Cose da fare").AppendLine().AppendLine("| Cosa | Chi | Entro | Minuto |").AppendLine("|---|---|---|---|");
            foreach (var a in v.Attivita) sb.AppendLine($"| {Md(a.Cosa)} | {Md(a.Chi)} | {Md(a.Entro)} | {a.Minuto} |");
            sb.AppendLine();
        }
        if (s.Riscritto != null && v.Riscritti.TryGetValue(s.Riscritto, out var r))
            sb.AppendLine("## " + s.Riscritto).AppendLine().AppendLine(r.Replace("• ", "- ")).AppendLine();
        if (s.Trascrizione)
        {
            sb.AppendLine("## Trascrizione").AppendLine();
            foreach (var p in v.Parti) sb.AppendLine($"**[{Tempo.Orario(p.Inizio)}]** {p.Testo}").AppendLine();
        }
        return sb.ToString();
    }

    static string Md(string s) => s.Replace("|", "\\|");

    static string RigaAttivita(Attivita a)
    {
        var sb = new StringBuilder(a.Cosa);
        if (a.Chi.Length > 0) sb.Append(" — ").Append(a.Chi);
        if (a.Entro.Length > 0) sb.Append(" — entro ").Append(a.Entro);
        if (a.Minuto.Length > 0) sb.Append($" [{a.Minuto}]");
        return sb.ToString();
    }

    public static string Srt(Voce v)
    {
        var sb = new StringBuilder();
        var n = 1;
        foreach (var s in v.Segmenti.Where(s => s.Testo.Trim().Length > 0))
        {
            var fine = s.Fine > s.Inizio ? s.Fine : s.Inizio + 2;
            sb.AppendLine((n++).ToString()).AppendLine($"{OraSrt(s.Inizio)} --> {OraSrt(fine)}").AppendLine(s.Testo.Trim()).AppendLine();
        }
        return sb.ToString();
    }

    static string OraSrt(double sec)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, sec));
        return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00},{t.Milliseconds:000}";
    }

    // ---------- Word (.docx scritto a mano: è uno zip di XML) ----------

    static void Docx(Voce v, string percorso, SceltaEsportazione s)
    {
        var corpo = new StringBuilder();
        corpo.Append(Par(v.Nome, "Title")).Append(Par(Intestazione(v), "Subtitle"));
        if (s.Riassunto && v.Riassunto != null)
        {
            corpo.Append(Par("Riassunto", "Heading1"));
            foreach (var riga in Righe(v.Riassunto)) corpo.Append(Par(riga, null));
        }
        if (s.Attivita && v.Attivita is { Count: > 0 })
        {
            corpo.Append(Par("Cose da fare", "Heading1")).Append(TabellaAttivita(v.Attivita));
        }
        if (s.Riscritto != null && v.Riscritti.TryGetValue(s.Riscritto, out var r))
        {
            corpo.Append(Par(s.Riscritto, "Heading1"));
            foreach (var riga in Righe(r)) corpo.Append(Par(riga, null));
        }
        if (s.Trascrizione)
        {
            corpo.Append(Par("Trascrizione", "Heading1"));
            foreach (var p in v.Parti)
            {
                corpo.Append(Par($"[{Tempo.Orario(p.Inizio)}]", "Orario"));
                foreach (var riga in Righe(p.Testo)) corpo.Append(Par(riga, null));
            }
        }

        var documento =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>" +
            corpo +
            "<w:sectPr><w:pgSz w:w=\"11906\" w:h=\"16838\"/><w:pgMar w:top=\"1134\" w:right=\"1134\" w:bottom=\"1134\" w:left=\"1134\" w:header=\"709\" w:footer=\"709\" w:gutter=\"0\"/></w:sectPr>" +
            "</w:body></w:document>";

        if (File.Exists(percorso)) File.Delete(percorso);
        using var zip = ZipFile.Open(percorso, ZipArchiveMode.Create);
        VoceZip(zip, "[Content_Types].xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
            "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>" +
            "<Override PartName=\"/word/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml\"/>" +
            "</Types>");
        VoceZip(zip, "_rels/.rels",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>" +
            "</Relationships>");
        VoceZip(zip, "word/_rels/document.xml.rels",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>" +
            "</Relationships>");
        VoceZip(zip, "word/document.xml", documento);
        VoceZip(zip, "word/styles.xml", Stili);
    }

    static void VoceZip(ZipArchive zip, string nome, string xml)
    {
        var e = zip.CreateEntry(nome, CompressionLevel.Optimal);
        using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
        w.Write(xml);
    }

    static IEnumerable<string> Righe(string t) =>
        t.Replace("\r", "").Split('\n').Select(r => r.TrimEnd()).Where(r => r.Length > 0);

    static string X(string s) => SecurityElement.Escape(s) ?? "";

    static string Par(string testo, string? stile)
    {
        var p = stile != null ? $"<w:pPr><w:pStyle w:val=\"{stile}\"/></w:pPr>" : "";
        return $"<w:p>{p}<w:r><w:t xml:space=\"preserve\">{X(testo)}</w:t></w:r></w:p>";
    }

    static string Cella(string testo, int larghezza, bool intestazione)
    {
        var sfondo = intestazione ? "<w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"EDE7F6\"/>" : "";
        var grassetto = intestazione ? "<w:rPr><w:b/></w:rPr>" : "";
        return $"<w:tc><w:tcPr><w:tcW w:w=\"{larghezza}\" w:type=\"dxa\"/>{sfondo}</w:tcPr>" +
               $"<w:p><w:pPr><w:spacing w:after=\"0\"/></w:pPr><w:r>{grassetto}<w:t xml:space=\"preserve\">{X(testo)}</w:t></w:r></w:p></w:tc>";
    }

    static string TabellaAttivita(List<Attivita> elenco)
    {
        int[] l = [4600, 1900, 1900, 1200];
        var sb = new StringBuilder();
        sb.Append("<w:tbl><w:tblPr><w:tblW w:w=\"9600\" w:type=\"dxa\"/>" +
                  "<w:tblBorders><w:top w:val=\"single\" w:sz=\"4\" w:color=\"D0CCE0\"/><w:bottom w:val=\"single\" w:sz=\"4\" w:color=\"D0CCE0\"/>" +
                  "<w:insideH w:val=\"single\" w:sz=\"4\" w:color=\"D0CCE0\"/></w:tblBorders>" +
                  "<w:tblCellMar><w:top w:w=\"60\" w:type=\"dxa\"/><w:left w:w=\"100\" w:type=\"dxa\"/><w:bottom w:w=\"60\" w:type=\"dxa\"/><w:right w:w=\"100\" w:type=\"dxa\"/></w:tblCellMar>" +
                  "</w:tblPr><w:tblGrid>");
        foreach (var x in l) sb.Append($"<w:gridCol w:w=\"{x}\"/>");
        sb.Append("</w:tblGrid>");
        sb.Append("<w:tr>").Append(Cella("Cosa", l[0], true)).Append(Cella("Chi", l[1], true))
            .Append(Cella("Entro", l[2], true)).Append(Cella("Minuto", l[3], true)).Append("</w:tr>");
        foreach (var a in elenco)
            sb.Append("<w:tr>").Append(Cella(a.Cosa, l[0], false)).Append(Cella(a.Chi, l[1], false))
                .Append(Cella(a.Entro, l[2], false)).Append(Cella(a.Minuto, l[3], false)).Append("</w:tr>");
        sb.Append("</w:tbl>").Append(Par("", null));
        return sb.ToString();
    }

    const string Stili =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<w:styles xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
        "<w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii=\"Calibri\" w:hAnsi=\"Calibri\" w:cs=\"Calibri\"/><w:sz w:val=\"22\"/><w:lang w:val=\"it-IT\"/></w:rPr></w:rPrDefault>" +
        "<w:pPrDefault><w:pPr><w:spacing w:after=\"120\" w:line=\"276\" w:lineRule=\"auto\"/></w:pPr></w:pPrDefault></w:docDefaults>" +
        "<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/></w:style>" +
        "<w:style w:type=\"paragraph\" w:styleId=\"Title\"><w:name w:val=\"Title\"/><w:basedOn w:val=\"Normal\"/><w:pPr><w:spacing w:after=\"60\"/></w:pPr>" +
        "<w:rPr><w:b/><w:color w:val=\"3C3489\"/><w:sz w:val=\"40\"/></w:rPr></w:style>" +
        "<w:style w:type=\"paragraph\" w:styleId=\"Subtitle\"><w:name w:val=\"Subtitle\"/><w:basedOn w:val=\"Normal\"/><w:pPr><w:spacing w:after=\"240\"/></w:pPr>" +
        "<w:rPr><w:color w:val=\"6B6880\"/></w:rPr></w:style>" +
        "<w:style w:type=\"paragraph\" w:styleId=\"Heading1\"><w:name w:val=\"heading 1\"/><w:basedOn w:val=\"Normal\"/><w:next w:val=\"Normal\"/>" +
        "<w:pPr><w:keepNext/><w:spacing w:before=\"280\" w:after=\"100\"/><w:outlineLvl w:val=\"0\"/></w:pPr><w:rPr><w:b/><w:color w:val=\"5E35B1\"/><w:sz w:val=\"28\"/></w:rPr></w:style>" +
        "<w:style w:type=\"paragraph\" w:styleId=\"Orario\"><w:name w:val=\"Orario\"/><w:basedOn w:val=\"Normal\"/><w:pPr><w:keepNext/><w:spacing w:before=\"120\" w:after=\"20\"/></w:pPr>" +
        "<w:rPr><w:color w:val=\"7E57C2\"/><w:sz w:val=\"18\"/></w:rPr></w:style>" +
        "</w:styles>";
}
