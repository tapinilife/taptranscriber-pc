using System.Text.Json.Serialization;

namespace TapTranscriberPC;

enum StatoLavoro { InAttesa, Preparazione, Trascrizione, Testo, InPausa, Errore }

/// <summary>Un pezzo di audio da circa 5 minuti (cifrato su disco) e il suo testo, quando c'è.</summary>
sealed class Pezzo
{
    public int Indice { get; set; }
    public double Inizio { get; set; }
    public double Durata { get; set; }
    public bool Silenzioso { get; set; }
    public string? Testo { get; set; }
    public List<Segmento>? Segmenti { get; set; }
    public string? Servizio { get; set; }

    [JsonIgnore] public string NomeFile => $"pezzo-{Indice:000}.dat";
}

/// <summary>Un file in coda. Si salva a ogni passo: se il PC si spegne riparte dal pezzo dov'era.</summary>
sealed class Lavoro
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string File { get; set; } = "";
    public string Nome { get; set; } = "";
    public DateTime Aggiunto { get; set; } = DateTime.Now;
    public StatoLavoro Stato { get; set; } = StatoLavoro.InAttesa;
    public string? Messaggio { get; set; }
    public DateTime? Ripresa { get; set; }
    public int Tentativi { get; set; }
    public double Durata { get; set; }
    public bool Preparato { get; set; }
    public List<Pezzo> Pezzi { get; set; } = [];
    public bool TestoFatto { get; set; }
    public string? Riassunto { get; set; }
    public string? ServizioRiassunto { get; set; }
    public List<Attivita>? Attivita { get; set; }
    public string? ServizioAttivita { get; set; }

    [JsonIgnore] public double Avanzamento { get; set; }
    [JsonIgnore] public string Fase { get; set; } = "";
    [JsonIgnore] public string Cartella => Path.Combine(Percorsi.Lavori, Id.ToString("N"));
    [JsonIgnore] public int PezziFatti => Pezzi.Count(p => p.Testo != null);
}

/// <summary>Il lavoro si ferma e riprende da solo all'ora indicata.</summary>
sealed class Pausa(DateTime ripresa, string motivo) : Exception(motivo)
{
    public DateTime Ripresa { get; } = ripresa;
}

/// <summary>
/// Coda dei file da trascrivere: lavora in sottofondo, un file alla volta.
/// Se la quota gratuita finisce su tutti i servizi, il file resta in pausa e riparte da solo.
/// </summary>
static class Coda
{
    static readonly List<Lavoro> lavori = [];
    static readonly object Blocco = new();
    static readonly SemaphoreSlim sveglia = new(0);
    static CancellationTokenSource? fermati;
    static CancellationTokenSource? annullaCorrente;
    static Lavoro? corrente;
    static DateTime ultimaNotifica;

    /// <summary>Qualcosa è cambiato (può arrivare da qualsiasi thread).</summary>
    public static event Action? Cambiato;
    /// <summary>Un file è finito ed è nell'archivio.</summary>
    public static event Action<Voce>? Finito;

    public static List<Lavoro> Lavori
    {
        get { lock (Blocco) return lavori.ToList(); }
    }

    public static int DaFare
    {
        get { lock (Blocco) return lavori.Count(l => l.Stato != StatoLavoro.Errore); }
    }

    public static void Carica()
    {
        var salvati = Cifratura.LeggiJson<List<Lavoro>>(Percorsi.Coda) ?? [];
        lock (Blocco)
        {
            lavori.Clear();
            foreach (var l in salvati)
            {
                if (l.Stato == StatoLavoro.Preparazione && !l.Preparato) l.Stato = StatoLavoro.InAttesa;
                lavori.Add(l);
            }
        }
        // Cartelle di lavori non più in coda (per esempio dopo un arresto improvviso)
        try
        {
            var vivi = salvati.Select(l => l.Id.ToString("N")).ToHashSet();
            foreach (var d in Directory.GetDirectories(Percorsi.Lavori))
                if (!vivi.Contains(Path.GetFileName(d))) Directory.Delete(d, true);
        }
        catch (Exception e) { Registro.Errore("Pulizia lavori", e); }
    }

    static void Salva()
    {
        List<Lavoro> copia;
        lock (Blocco) copia = lavori.ToList();
        try { Cifratura.ScriviJson(Percorsi.Coda, copia); }
        catch (Exception e) { Registro.Errore("Salvataggio coda", e); }
    }

    static void Notifica(bool forza = true)
    {
        if (!forza && (DateTime.Now - ultimaNotifica).TotalMilliseconds < 300) return;
        ultimaNotifica = DateTime.Now;
        Cambiato?.Invoke();
    }

    /// <summary>Mette in coda i file (quelli non audio/video vengono scartati). Restituisce quanti sono entrati.</summary>
    public static int Aggiungi(IEnumerable<string> files)
    {
        var n = 0;
        lock (Blocco)
        {
            foreach (var f in files)
            {
                if (!System.IO.File.Exists(f) || !Sorgente.Supportato(f)) continue;
                var pieno = Path.GetFullPath(f);
                if (lavori.Any(l => string.Equals(l.File, pieno, StringComparison.OrdinalIgnoreCase))) continue;
                lavori.Add(new Lavoro { File = pieno, Nome = Path.GetFileNameWithoutExtension(pieno) });
                n++;
            }
        }
        if (n > 0)
        {
            Salva();
            Notifica();
            sveglia.Release();
        }
        return n;
    }

    public static void Togli(Lavoro l)
    {
        lock (Blocco) lavori.RemoveAll(x => x.Id == l.Id);
        if (corrente?.Id == l.Id) annullaCorrente?.Cancel();
        else Cancella(l);
        Salva();
        Notifica();
    }

    public static void Riprova(Lavoro l)
    {
        lock (Blocco)
        {
            var x = lavori.FirstOrDefault(a => a.Id == l.Id);
            if (x == null) return;
            x.Stato = x.Preparato ? StatoLavoro.Trascrizione : StatoLavoro.InAttesa;
            x.Ripresa = null;
            x.Messaggio = null;
            x.Tentativi = 0;
        }
        Salva();
        Notifica();
        sveglia.Release();
    }

    /// <summary>Riprova subito i lavori in pausa (per esempio dopo aver aggiunto una chiave).</summary>
    public static void RiprovaTutti()
    {
        foreach (var s in Servizi.Tutti) s.BloccoAudio = s.BloccoTesto = default;
        lock (Blocco)
            foreach (var l in lavori.Where(l => l.Stato is StatoLavoro.InPausa or StatoLavoro.Errore))
            {
                l.Stato = l.Preparato ? StatoLavoro.Trascrizione : StatoLavoro.InAttesa;
                l.Ripresa = null;
                l.Tentativi = 0;
            }
        Salva();
        Notifica();
        sveglia.Release();
    }

    static void Cancella(Lavoro l)
    {
        try { if (Directory.Exists(l.Cartella)) Directory.Delete(l.Cartella, true); }
        catch (Exception e) { Registro.Errore("Cancellazione lavoro", e); }
    }

    public static void Avvia()
    {
        if (fermati != null) return;
        fermati = new CancellationTokenSource();
        var ct = fermati.Token;
        Task.Run(() => Ciclo(ct));
    }

    public static void Ferma()
    {
        fermati?.Cancel();
        annullaCorrente?.Cancel();
        Salva();
    }

    static async Task Ciclo(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            Lavoro? l;
            DateTime? prossima;
            lock (Blocco)
            {
                var ora = DateTime.Now;
                l = lavori.FirstOrDefault(x => x.Stato is StatoLavoro.InAttesa or StatoLavoro.Preparazione
                                                   or StatoLavoro.Trascrizione or StatoLavoro.Testo
                                               || (x.Stato == StatoLavoro.InPausa && x.Ripresa <= ora));
                prossima = lavori.Where(x => x.Stato == StatoLavoro.InPausa && x.Ripresa != null).Min(x => x.Ripresa);
            }
            if (l == null)
            {
                var attesa = prossima is { } p ? p - DateTime.Now : TimeSpan.FromHours(1);
                if (attesa < TimeSpan.FromSeconds(1)) attesa = TimeSpan.FromSeconds(1);
                if (attesa > TimeSpan.FromHours(1)) attesa = TimeSpan.FromHours(1);
                try { await sveglia.WaitAsync(attesa, stop); }
                catch (OperationCanceledException) { return; }
                continue;
            }

            corrente = l;
            annullaCorrente = CancellationTokenSource.CreateLinkedTokenSource(stop);
            try
            {
                await Esegui(l, annullaCorrente.Token);
            }
            catch (OperationCanceledException)
            {
                if (!lavori.Contains(l)) Cancella(l); // tolto dall'utente
            }
            catch (Pausa p)
            {
                l.Stato = StatoLavoro.InPausa;
                l.Ripresa = p.Ripresa;
                l.Messaggio = p.Message;
                l.Fase = "";
            }
            catch (Exception e)
            {
                Registro.Errore("Lavoro", e);
                l.Stato = StatoLavoro.Errore;
                l.Messaggio = e is InvalidDataException or ErroreServizio ? e.Message : $"Errore imprevisto: {e.Message}";
                l.Fase = "";
            }
            finally
            {
                corrente = null;
                annullaCorrente.Dispose();
                annullaCorrente = null;
            }
            Salva();
            Notifica();
        }
    }

    static async Task Esegui(Lavoro l, CancellationToken ct)
    {
        var imp = Impostazioni.Correnti;
        l.Messaggio = null;

        // 1) Preparazione: divide in pezzi e li codifica (una volta sola)
        if (!l.Preparato)
        {
            if (!System.IO.File.Exists(l.File)) throw new InvalidDataException("Il file non c'è più: è stato spostato o cancellato.");
            if (!Servizi.AlmenoUnoPronto)
                throw new Pausa(DateTime.Now.AddHours(1), "Manca una chiave: inseriscila nelle Impostazioni.");
            l.Stato = StatoLavoro.Preparazione;
            l.Fase = "Preparo l'audio";
            Notifica();
            Directory.CreateDirectory(l.Cartella);
            var pezzi = await Task.Run(() => Preparatore.Prepara(l.File, l.Cartella, p =>
            {
                l.Avanzamento = p * 0.1;
                Notifica(forza: false);
            }, ct), ct);
            l.Pezzi = pezzi;
            l.Durata = pezzi.Sum(p => p.Durata);
            l.Preparato = true;
            Salva();
        }

        // 2) Trascrizione, pezzo per pezzo
        l.Stato = StatoLavoro.Trascrizione;
        foreach (var p in l.Pezzi.Where(p => p.Testo == null))
        {
            ct.ThrowIfCancellationRequested();
            l.Avanzamento = 0.1 + 0.8 * l.PezziFatti / Math.Max(1, l.Pezzi.Count);
            if (p.Silenzioso)
            {
                p.Testo = "";
                p.Segmenti = [];
                continue;
            }
            var ogg = Cifratura.LeggiFile(Path.Combine(l.Cartella, p.NomeFile))
                      ?? throw new InvalidDataException("Un pezzo di audio preparato è sparito: togli il file e rimettilo in coda.");
            var (t, servizio) = await TrascriviPezzo(l, p, ogg, ct);
            var testo = t.Testo;
            if (imp.PunteggiaturaAutomatica)
            {
                l.Fase = $"Sistemo la punteggiatura ({p.Indice + 1} di {l.Pezzi.Count})";
                Notifica();
                testo = await Elaboratore.Punteggiatura(testo, ct) ?? testo;
            }
            p.Testo = testo;
            p.Segmenti = t.Segmenti;
            p.Servizio = servizio;
            l.Tentativi = 0;
            imp.AggiungiUso(servizio, p.Durata);
            Salva();
            Notifica();
        }

        // 3) Riassunto e attività (se richiesti)
        if (imp.RiassuntoAutomatico && !l.TestoFatto)
        {
            l.Stato = StatoLavoro.Testo;
            l.Avanzamento = 0.92;
            var voce = Archivio.DaLavoro(l); // solo per avere il testo completo
            if (voce.TestoCompleto.Trim().Length > 0)
            {
                try
                {
                    if (l.Riassunto == null)
                    {
                        l.Fase = "Preparo il riassunto";
                        Notifica();
                        (l.Riassunto, l.ServizioRiassunto) = await Elaboratore.Riassunto(voce.TestoCompleto, ct);
                        Salva();
                    }
                    if (l.Attivita == null)
                    {
                        l.Fase = "Cerco le cose da fare";
                        Notifica();
                        (l.Attivita, l.ServizioAttivita) = await Elaboratore.ElencoAttivita(voce.TestoConTempi(), ct);
                    }
                }
                catch (QuotaFinita q)
                {
                    throw new Pausa(DateTime.Now + q.Attesa, "Trascrizione pronta; riassunto in attesa della quota gratuita.");
                }
                catch (ErroreServizio e) when (!e.Temporaneo || l.Tentativi >= 2)
                {
                    // Il riassunto si può rifare dall'archivio: non blocca la trascrizione
                    Registro.Scrivi("Riassunto automatico non riuscito: " + e.Message);
                }
                catch (ErroreServizio e)
                {
                    l.Tentativi++;
                    throw new Pausa(DateTime.Now.AddMinutes(5), e.Message);
                }
            }
            l.TestoFatto = true;
            Salva();
        }

        // 4) Nell'archivio
        l.Fase = "Salvo nell'archivio";
        Notifica();
        var v = Archivio.Archivia(l);
        lock (Blocco) lavori.RemoveAll(x => x.Id == l.Id);
        Cancella(l);
        Salva();
        Finito?.Invoke(v);
    }

    static async Task<(Trascrizione, string)> TrascriviPezzo(Lavoro l, Pezzo p, byte[] ogg, CancellationToken ct)
    {
        var errori = new List<string>();
        DateTime? ripresa = null;
        var pronti = Servizi.PerTrascrivere.Where(s => s.Pronto).ToList();
        if (pronti.Count == 0)
            throw new Pausa(DateTime.Now.AddHours(1), "Nessun servizio pronto: inserisci una chiave nelle Impostazioni.");

        foreach (var s in pronti)
        {
            if (s.BloccoAudio > DateTime.Now)
            {
                ripresa = ripresa == null || s.BloccoAudio < ripresa ? s.BloccoAudio : ripresa;
                continue;
            }
            l.Fase = $"Trascrivo il pezzo {p.Indice + 1} di {l.Pezzi.Count} con {s.Nome}";
            Notifica();
            try
            {
                var t = await s.Trascrivi(ogg, p.Durata, ct);
                return (t, s.Id);
            }
            catch (QuotaFinita q)
            {
                s.BloccoAudio = DateTime.Now + q.Attesa;
                ripresa = ripresa == null || s.BloccoAudio < ripresa ? s.BloccoAudio : ripresa;
                errori.Add(q.Message);
            }
            catch (ErroreServizio e)
            {
                errori.Add(e.Message);
            }
        }

        // Almeno un servizio ha solo la quota finita: si aspetta quello che riparte prima
        if (ripresa != null)
            throw new Pausa(ripresa.Value, $"Quota gratuita finita su tutti i servizi · {l.PezziFatti} pezzi su {l.Pezzi.Count} già fatti");

        // Tutti in errore (rete assente, servizio giù...): si riprova fra poco, poi ci si arrende
        l.Tentativi++;
        var motivo = string.Join(" · ", errori.Distinct());
        if (l.Tentativi >= 4) throw new ErroreServizio(motivo);
        throw new Pausa(DateTime.Now.AddMinutes(5 * l.Tentativi), motivo);
    }
}
