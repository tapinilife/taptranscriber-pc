namespace TapTranscriberPC;

/// <summary>Impostazioni dell'app (in chiaro: non contengono segreti). Le chiavi stanno in <see cref="Chiavi"/>.</summary>
sealed class Impostazioni
{
    public bool PrimoAvvioFatto { get; set; }

    /// <summary>"it" = audio in italiano; "" = riconosce la lingua da solo.</summary>
    public string Lingua { get; set; } = "it";

    public List<string> OrdineTrascrizione { get; set; } = ["groq", "cloudflare", "mistral", "gemini"];
    public List<string> OrdineTesto { get; set; } = ["mistral", "groq", "cloudflare", "gemini"];

    /// <summary>Servizi spenti dall'utente. Gemini parte spento perché nel piano gratuito addestra sui dati.</summary>
    public HashSet<string> Spenti { get; set; } = ["gemini"];

    /// <summary>L'utente ha confermato di aver spento l'addestramento nel pannello di Mistral.</summary>
    public bool MistralAddestramentoSpento { get; set; }

    public bool PunteggiaturaAutomatica { get; set; } = true;
    public bool RiassuntoAutomatico { get; set; } = true;
    public bool ConservaAudio { get; set; } = true;
    public bool Sottofondo { get; set; } = true;
    public bool AvvioConWindows { get; set; }
    public bool InviaA { get; set; } = true;
    public bool MenuTastoDestro { get; set; } = true;

    public string? VersioneSaltata { get; set; }
    public DateTime UltimoControlloAggiornamenti { get; set; }

    /// <summary>Secondi di audio trascritti oggi per servizio (solo per mostrarli).</summary>
    public string GiornoUso { get; set; } = "";
    public Dictionary<string, double> UsoOggi { get; set; } = new();

    // ---------- salvataggio ----------

    static Impostazioni? correnti;
    static readonly object Blocco = new();

    public static Impostazioni Correnti => correnti ??= Carica();

    static Impostazioni Carica()
    {
        var i = Cifratura.LeggiJson<Impostazioni>(Percorsi.Impostazioni, cifrato: false) ?? new Impostazioni();
        // Servizi aggiunti in versioni nuove: in fondo agli elenchi
        foreach (var id in Servizi.Tutti.Select(s => s.Id))
        {
            if (Servizi.Trova(id)!.Trascrive && !i.OrdineTrascrizione.Contains(id)) i.OrdineTrascrizione.Add(id);
            if (Servizi.Trova(id)!.Scrive && !i.OrdineTesto.Contains(id)) i.OrdineTesto.Add(id);
        }
        return i;
    }

    public void Salva()
    {
        lock (Blocco)
        {
            try { Cifratura.ScriviJson(Percorsi.Impostazioni, this, cifra: false); }
            catch (Exception e) { Registro.Errore("Salvataggio impostazioni", e); }
        }
    }

    public void AggiungiUso(string servizio, double secondi)
    {
        lock (Blocco)
        {
            var oggi = DateTime.Today.ToString("yyyy-MM-dd");
            if (GiornoUso != oggi)
            {
                GiornoUso = oggi;
                UsoOggi.Clear();
            }
            UsoOggi[servizio] = UsoOggi.GetValueOrDefault(servizio) + secondi;
        }
        Salva();
    }

    public double UsoDiOggi(string servizio) =>
        GiornoUso == DateTime.Today.ToString("yyyy-MM-dd") ? UsoOggi.GetValueOrDefault(servizio) : 0;
}

/// <summary>
/// Chiavi API: solo su questo PC, nel file chiavi.dat cifrato con la protezione di Windows (DPAPI).
/// Mai nel codice, mai su GitHub, mai in file in chiaro.
/// </summary>
static class Chiavi
{
    static Dictionary<string, string>? valori;
    static readonly object Blocco = new();

    static Dictionary<string, string> Valori
    {
        get
        {
            lock (Blocco)
                return valori ??= Cifratura.LeggiJson<Dictionary<string, string>>(Percorsi.Chiavi) ?? new();
        }
    }

    public static string Leggi(string nome) => Valori.GetValueOrDefault(nome) ?? "";

    public static void Scrivi(string nome, string valore)
    {
        lock (Blocco)
        {
            valore = valore.Trim();
            if (valore.Length == 0) Valori.Remove(nome);
            else Valori[nome] = valore;
            Cifratura.ScriviJson(Percorsi.Chiavi, Valori);
        }
    }

    /// <summary>gsk_••••X2Q</summary>
    public static string Mascherata(string k) =>
        k.Length <= 8 ? "••••" : $"{k[..Math.Min(4, k.Length / 3)]}••••{k[^3..]}";
}
