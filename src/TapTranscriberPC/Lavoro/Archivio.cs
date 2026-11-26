using System.Text.Json.Serialization;

namespace TapTranscriberPC;

/// <summary>Un paragrafo della trascrizione con il suo orario d'inizio.</summary>
sealed class Parte
{
    public double Inizio { get; set; }
    public string Testo { get; set; } = "";
}

sealed class PezzoAudio
{
    public double Inizio { get; set; }
    public double Durata { get; set; }
    public string NomeFile { get; set; } = "";
}

/// <summary>Una trascrizione nell'archivio, con riassunto, attività, testi riscritti e audio ridotto.</summary>
sealed class Voce
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Nome { get; set; } = "";
    public string FileOrigine { get; set; } = "";
    public DateTime Data { get; set; } = DateTime.Now;
    public double Durata { get; set; }
    public List<string> Servizi { get; set; } = [];
    public List<Parte> Parti { get; set; } = [];
    public List<Segmento> Segmenti { get; set; } = [];
    public string? Riassunto { get; set; }
    public string? ServizioRiassunto { get; set; }
    public List<Attivita>? Attivita { get; set; }
    public string? ServizioAttivita { get; set; }
    public Dictionary<string, string> Riscritti { get; set; } = new();
    public Dictionary<string, string> ServiziRiscritti { get; set; } = new();
    public List<PezzoAudio> Audio { get; set; } = [];

    [JsonIgnore] public string Cartella => Path.Combine(Percorsi.Archivio, Id.ToString("N"));

    [JsonIgnore] public string TestoCompleto => string.Join("\n\n", Parti.Select(p => p.Testo).Where(t => t.Length > 0));

    /// <summary>Testo con un orario [mm:ss] circa ogni minuto: serve per l'elenco attività.</summary>
    public string TestoConTempi()
    {
        var sb = new StringBuilder();
        var ultimo = -1000.0;
        foreach (var s in Segmenti)
        {
            if (s.Inizio - ultimo >= 60)
            {
                sb.Append('\n').Append('[').Append(Tempo.Orario(s.Inizio)).Append("] ");
                ultimo = s.Inizio;
            }
            sb.Append(s.Testo).Append(' ');
        }
        return sb.Length > 0 ? sb.ToString().Trim() : TestoCompleto;
    }

    [JsonIgnore] public long Dimensione
    {
        get
        {
            try { return new DirectoryInfo(Cartella).EnumerateFiles().Sum(f => f.Length); }
            catch { return 0; }
        }
    }
}

/// <summary>
/// Archivio sul disco, in %LOCALAPPDATA%\TapTranscriberPC\Archivio: una cartella per trascrizione,
/// tutto cifrato con la protezione di Windows. Si elimina una voce, solo gli audio o tutto.
/// </summary>
static class Archivio
{
    static readonly List<Voce> voci = [];
    static readonly object Blocco = new();

    public static event Action? Cambiato;

    public static List<Voce> Voci
    {
        get { lock (Blocco) return voci.OrderByDescending(v => v.Data).ToList(); }
    }

    public static void Carica()
    {
        var caricate = new List<Voce>();
        foreach (var d in Directory.GetDirectories(Percorsi.Archivio))
        {
            var v = Cifratura.LeggiJson<Voce>(Path.Combine(d, "voce.dat"));
            if (v != null && v.Id.ToString("N") == Path.GetFileName(d)) caricate.Add(v);
        }
        lock (Blocco)
        {
            voci.Clear();
            voci.AddRange(caricate);
        }
    }

    public static void Salva(Voce v)
    {
        Directory.CreateDirectory(v.Cartella);
        Cifratura.ScriviJson(Path.Combine(v.Cartella, "voce.dat"), v);
        lock (Blocco)
            if (!voci.Contains(v)) voci.Add(v);
        Cambiato?.Invoke();
    }

    /// <summary>Costruisce la voce dal lavoro (senza salvarla).</summary>
    public static Voce DaLavoro(Lavoro l)
    {
        var v = new Voce
        {
            Nome = l.Nome,
            FileOrigine = l.File,
            Durata = l.Durata,
            Riassunto = l.Riassunto,
            ServizioRiassunto = l.ServizioRiassunto,
            Attivita = l.Attivita,
            ServizioAttivita = l.ServizioAttivita,
        };
        foreach (var p in l.Pezzi)
        {
            if (!string.IsNullOrWhiteSpace(p.Testo))
                v.Parti.Add(new Parte { Inizio = p.Inizio, Testo = p.Testo!.Trim() });
            foreach (var s in p.Segmenti ?? [])
                v.Segmenti.Add(new Segmento(p.Inizio + s.Inizio, p.Inizio + Math.Min(s.Fine, p.Durata), s.Testo));
            if (p.Servizio != null && !v.Servizi.Contains(p.Servizio)) v.Servizi.Add(p.Servizio);
        }
        return v;
    }

    /// <summary>Sposta il lavoro finito nell'archivio (con l'audio ridotto, se l'utente lo vuole).</summary>
    public static Voce Archivia(Lavoro l)
    {
        var v = DaLavoro(l);
        Directory.CreateDirectory(v.Cartella);
        if (Impostazioni.Correnti.ConservaAudio)
        {
            foreach (var p in l.Pezzi)
            {
                var da = Path.Combine(l.Cartella, p.NomeFile);
                if (!File.Exists(da)) continue;
                File.Move(da, Path.Combine(v.Cartella, p.NomeFile), overwrite: true);
                v.Audio.Add(new PezzoAudio { Inizio = p.Inizio, Durata = p.Durata, NomeFile = p.NomeFile });
            }
        }
        Salva(v);
        return v;
    }

    public static IEnumerable<byte[]> LeggiAudio(Voce v)
    {
        foreach (var a in v.Audio.OrderBy(a => a.Inizio))
        {
            var b = Cifratura.LeggiFile(Path.Combine(v.Cartella, a.NomeFile));
            if (b != null) yield return b;
        }
    }

    public static void Elimina(Voce v)
    {
        lock (Blocco) voci.Remove(v);
        try { if (Directory.Exists(v.Cartella)) Directory.Delete(v.Cartella, true); }
        catch (Exception e) { Registro.Errore("Eliminazione voce", e); }
        Cambiato?.Invoke();
    }

    public static void EliminaTutto()
    {
        foreach (var v in Voci) Elimina(v);
    }

    /// <summary>Toglie solo gli audio ridotti, tiene i testi.</summary>
    public static void TogliAudio()
    {
        foreach (var v in Voci.Where(v => v.Audio.Count > 0))
        {
            foreach (var a in v.Audio)
            {
                try { File.Delete(Path.Combine(v.Cartella, a.NomeFile)); }
                catch (Exception e) { Registro.Errore("Eliminazione audio", e); }
            }
            v.Audio.Clear();
            Salva(v);
        }
    }

    public static long Spazio => Voci.Sum(v => v.Dimensione);
}
