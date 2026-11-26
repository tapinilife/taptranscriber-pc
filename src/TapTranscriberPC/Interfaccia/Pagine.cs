using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace TapTranscriberPC;

/// <summary>Trascinamento, scelta dei file e coda.</summary>
sealed class PaginaTrascrivi : Pagina
{
    readonly FinestraPrincipale finestra;
    readonly StackPanel elenco = new();
    readonly TextBlock uso = Tema.Piccolo("");

    public PaginaTrascrivi(FinestraPrincipale f)
    {
        finestra = f;
        Corpo.Children.Add(Tema.Titolo("Trascrivi"));
        Corpo.Children.Add(Tema.Sotto("Riunioni, vocali, video: anche di ore. Il testo lo trovi poi nell'Archivio."));

        var scegli = Tema.Bottone("Scegli file…", Scegli, primario: true);
        scegli.HorizontalAlignment = HorizontalAlignment.Center;
        scegli.Margin = new Thickness(0, 12, 0, 0);
        var dentro = Tema.Colonna(
            Tema.T("Trascina qui audio o video", 17, Tema.ViolaTesto, grassetto: true),
            Tema.Piccolo("mp3, m4a, wav, ogg, opus, mp4, mov, wma… · anche dal tasto destro: Invia a → TapTranscriber PC", Tema.ViolaTesto),
            scegli);
        foreach (var x in dentro.Children.OfType<TextBlock>()) x.TextAlignment = TextAlignment.Center;
        Corpo.Children.Add(Tema.Tratteggio(dentro));

        Corpo.Children.Add(Tema.RigaLarga(Tema.T("Coda", 16, grassetto: true), uso));
        elenco.Margin = new Thickness(0, 8, 0, 0);
        Corpo.Children.Add(elenco);

        Loaded += (_, _) => { Coda.Cambiato += Cambiato; Archivio.Cambiato += Cambiato; };
        Unloaded += (_, _) => { Coda.Cambiato -= Cambiato; Archivio.Cambiato -= Cambiato; };
        Aggiorna();
    }

    void Cambiato() => Dispatcher.BeginInvoke(Aggiorna);

    void Scegli()
    {
        var d = new OpenFileDialog
        {
            Title = "Scegli audio o video da trascrivere",
            Multiselect = true,
            Filter = "Audio e video|" + string.Join(";", Sorgente.Estensioni.Select(e => "*" + e)) + "|Tutti i file|*.*",
        };
        if (d.ShowDialog(finestra) != true) return;
        if (Coda.Aggiungi(d.FileNames) == 0) Tema.Avvisa(finestra, "Nessun file audio o video da aggiungere (o sono già in coda).");
    }

    void Aggiorna()
    {
        var imp = Impostazioni.Correnti;
        var parti = Servizi.PerTrascrivere.Where(s => s.Pronto && s.SecondiAlGiorno != null)
            .Select(s => $"{s.Nome} {Tempo.Durata(imp.UsoDiOggi(s.Id))} su {Tempo.Durata(s.SecondiAlGiorno!.Value)}");
        uso.Text = "Oggi: " + string.Join(" · ", parti);
        uso.Visibility = parti.Any() ? Visibility.Visible : Visibility.Collapsed;

        elenco.Children.Clear();
        if (!Servizi.AlmenoUnoPronto)
        {
            elenco.Children.Add(Tema.Scheda(Tema.RigaLarga(
                Tema.Colonna(Tema.T("Manca una chiave", grassetto: true),
                    Tema.Piccolo("Per trascrivere serve almeno una chiave gratuita (Groq è la più comoda).")),
                Tema.Bottone("Inserisci chiave", () => finestra.Vai(Sezione.Impostazioni), primario: true)), sfondo: Tema.ArancioT));
        }

        var lavori = Coda.Lavori;
        foreach (var l in lavori) elenco.Children.Add(SchedaLavoro(l));

        var recenti = Archivio.Voci.Where(v => (DateTime.Now - v.Data).TotalHours < 24).Take(5).ToList();
        foreach (var v in recenti) elenco.Children.Add(SchedaFatta(v));

        if (lavori.Count == 0 && recenti.Count == 0)
            elenco.Children.Add(Tema.Piccolo("Nessun file in coda. Trascinane uno qui sopra, oppure dal tasto destro: Invia a → TapTranscriber PC."));
    }

    UIElement SchedaLavoro(Lavoro l)
    {
        var dettagli = new List<string>();
        if (l.Durata > 0) dettagli.Add(Tempo.Durata(l.Durata));
        string glifo;
        Border tag;
        var azioni = new List<UIElement>();
        var inCorso = l.Stato is StatoLavoro.Preparazione or StatoLavoro.Trascrizione or StatoLavoro.Testo && l.Fase.Length > 0;

        switch (l.Stato)
        {
            case StatoLavoro.InPausa:
                glifo = "";
                tag = Tema.Tag(l.Ripresa is { } r ? $"Riprende alle {r:HH:mm}" : "In pausa", Tema.TipoTag.Arancio);
                if (l.Messaggio != null) dettagli.Add(l.Messaggio);
                azioni.Add(Tema.Bottone("Riprova ora", () => Coda.Riprova(l), piccolo: true));
                break;
            case StatoLavoro.Errore:
                glifo = "";
                tag = Tema.Tag("Errore", Tema.TipoTag.Rosso);
                if (l.Messaggio != null) dettagli.Add(l.Messaggio);
                azioni.Add(Tema.Bottone("Riprova", () => Coda.Riprova(l), piccolo: true));
                break;
            default:
                if (inCorso)
                {
                    glifo = "";
                    tag = Tema.Tag("In corso", Tema.TipoTag.Blu);
                    dettagli.Add(l.Fase);
                }
                else
                {
                    glifo = "";
                    tag = Tema.Tag("In attesa", Tema.TipoTag.Viola);
                    if (l.Preparato) dettagli.Add($"{l.PezziFatti} pezzi su {l.Pezzi.Count} già fatti");
                }
                break;
        }
        azioni.Add(Tema.Bottone("Togli", () =>
        {
            if (Tema.Chiedi(finestra, $"Togliere \"{l.Nome}\" dalla coda?\nIl file originale non viene toccato.") == MessageBoxResult.Yes)
                Coda.Togli(l);
        }, piccolo: true));

        var testo = Tema.Colonna(Tema.T(l.Nome, grassetto: true), Tema.Piccolo(string.Join(" · ", dettagli)));
        if (inCorso)
            testo.Children.Add(new ProgressBar
            {
                Height = 4,
                Margin = new Thickness(0, 6, 0, 0),
                Minimum = 0,
                Maximum = 1,
                Value = l.Avanzamento,
                IsIndeterminate = l.Avanzamento <= 0,
                Foreground = Tema.Viola,
                Background = Tema.Bordo,
                BorderThickness = new Thickness(0),
            });
        var destra = new List<UIElement> { tag };
        destra.AddRange(azioni);
        var riga = Tema.RigaLarga(testo, destra.ToArray());
        return Tema.Scheda(Avvolgi(Tema.Quadrato(glifo), riga));
    }

    UIElement SchedaFatta(Voce v)
    {
        var testo = Tema.Colonna(Tema.T(v.Nome, grassetto: true),
            Tema.Piccolo($"{Tempo.Durata(v.Durata)} · finita {Tempo.Data(v.Data)}" +
                         (v.Riassunto != null ? " · riassunto e attività pronti" : "")));
        var riga = Tema.RigaLarga(testo, Tema.Tag("Fatto", Tema.TipoTag.Verde), Tema.Bottone("Apri", () => finestra.ApriVoce(v), piccolo: true));
        return Tema.Scheda(Avvolgi(Tema.Quadrato("", Tema.VerdeT, Tema.Verde), riga));
    }

    /// <summary>Icona a sinistra e contenuto che si allarga.</summary>
    static Grid Avvolgi(UIElement icona, UIElement contenuto)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(icona);
        Grid.SetColumn(contenuto, 1);
        g.Children.Add(contenuto);
        return g;
    }
}

/// <summary>Archivio: ricerca, apertura, eliminazione.</summary>
sealed class PaginaArchivio : Pagina
{
    readonly FinestraPrincipale finestra;
    readonly StackPanel elenco = new();
    readonly TextBlock riepilogo = Tema.Sotto("");
    readonly TextBox cerca = new() { MinWidth = 240, Padding = new Thickness(8, 5, 8, 5), VerticalContentAlignment = VerticalAlignment.Center };

    public PaginaArchivio(FinestraPrincipale f)
    {
        finestra = f;
        var segnaposto = Tema.Piccolo("Cerca nelle trascrizioni");
        segnaposto.IsHitTestVisible = false;
        segnaposto.Margin = new Thickness(10, 0, 0, 0);
        segnaposto.VerticalAlignment = VerticalAlignment.Center;
        var campo = new Grid { VerticalAlignment = VerticalAlignment.Center };
        campo.Children.Add(cerca);
        campo.Children.Add(segnaposto);
        cerca.TextChanged += (_, _) =>
        {
            segnaposto.Visibility = cerca.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
            Aggiorna();
        };

        Corpo.Children.Add(Tema.RigaLarga(Tema.Titolo("Archivio"), campo));
        Corpo.Children.Add(riepilogo);
        Corpo.Children.Add(elenco);

        var cartella = Tema.Collegamento("Apri la cartella", () => Process.Start("explorer.exe", Percorsi.Archivio), 12.5);
        cartella.VerticalAlignment = VerticalAlignment.Center;
        Corpo.Children.Add(new Border
        {
            Margin = new Thickness(0, 10, 0, 0),
            Child = Tema.RigaLarga(cartella,
                Tema.Bottone("Togli solo gli audio", () =>
                {
                    if (Tema.Chiedi(finestra, "Togliere l'audio ridotto da tutte le trascrizioni?\nI testi restano. Non si può annullare.") != MessageBoxResult.Yes) return;
                    Archivio.TogliAudio();
                }),
                Tema.Bottone("Elimina tutto", () =>
                {
                    if (Tema.Chiedi(finestra, "Eliminare TUTTE le trascrizioni e i loro audio?\nNon si può annullare.") != MessageBoxResult.Yes) return;
                    Archivio.EliminaTutto();
                }, rosso: true)),
        });

        Loaded += (_, _) => Archivio.Cambiato += Cambiato;
        Unloaded += (_, _) => Archivio.Cambiato -= Cambiato;
        Aggiorna();
    }

    void Cambiato() => Dispatcher.BeginInvoke(Aggiorna);

    void Aggiorna()
    {
        var tutte = Archivio.Voci;
        riepilogo.Text = tutte.Count == 0
            ? "Ancora vuoto: qui arrivano le trascrizioni finite."
            : $"{tutte.Count} {(tutte.Count == 1 ? "trascrizione" : "trascrizioni")} · {Tempo.Dimensione(Archivio.Spazio)} sul disco · tutto cifrato su questo PC";
        var q = cerca.Text.Trim();
        var voci = q.Length == 0
            ? tutte
            : tutte.Where(v => v.Nome.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                               || v.TestoCompleto.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                               || (v.Riassunto?.Contains(q, StringComparison.CurrentCultureIgnoreCase) ?? false)).ToList();
        elenco.Children.Clear();
        if (q.Length > 0 && voci.Count == 0) elenco.Children.Add(Tema.Piccolo("Nessuna trascrizione contiene questo testo."));
        foreach (var v in voci)
        {
            var tag = new StackPanel { Orientation = Orientation.Horizontal };
            if (v.Riassunto != null) tag.Children.Add(Tema.Tag("Riassunto", Tema.TipoTag.Viola));
            if (v.Attivita != null) tag.Children.Add(Tema.Tag("Attività", Tema.TipoTag.Viola));
            if (v.Riscritti.Count > 0) tag.Children.Add(Tema.Tag("Riscritto", Tema.TipoTag.Viola));
            if (v.Audio.Count > 0) tag.Children.Add(Tema.Tag("Audio", Tema.TipoTag.Neutro));
            var testo = Tema.Colonna(Tema.T(v.Nome, grassetto: true), Tema.Piccolo($"{Tempo.Data(v.Data)} · {Tempo.Durata(v.Durata)}"));
            var elimina = Tema.Bottone("Elimina", () =>
            {
                if (Tema.Chiedi(finestra, $"Eliminare \"{v.Nome}\" con il suo audio?\nNon si può annullare.") == MessageBoxResult.Yes)
                    Archivio.Elimina(v);
            }, rosso: true, piccolo: true);
            var riga = Tema.RigaLarga(testo, tag, Tema.Bottone("Apri", () => finestra.ApriVoce(v), piccolo: true), elimina);
            var scheda = Tema.Scheda(riga, new Thickness(16, 10, 12, 10));
            scheda.Cursor = System.Windows.Input.Cursors.Hand;
            scheda.MouseLeftButtonUp += (_, e) =>
            {
                if (e.OriginalSource is DependencyObject o && TrovaBottone(o)) return;
                finestra.ApriVoce(v);
            };
            elenco.Children.Add(scheda);
        }
    }

    static bool TrovaBottone(DependencyObject o)
    {
        for (var x = o; x != null; x = VisualTreeHelper.GetParent(x))
            if (x is Button) return true;
        return false;
    }
}

/// <summary>Guida: come si usa, chiavi, privacy, domande.</summary>
sealed class PaginaGuida : Pagina
{
    public PaginaGuida(FinestraPrincipale f)
    {
        Corpo.Children.Add(Tema.Titolo("Guida"));
        var schede = new TabControl { Margin = new Thickness(0, 8, 0, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        schede.Items.Add(Scheda("Come si usa", ComeSiUsa()));
        schede.Items.Add(Scheda("Chiavi", Chiavi(f)));
        schede.Items.Add(Scheda("Privacy", Privacy()));
        schede.Items.Add(Scheda("Domande", Domande()));
        Corpo.Children.Add(schede);
    }

    static TabItem Scheda(string titolo, UIElement contenuto) => new()
    {
        Header = titolo,
        Content = new Border { Padding = new Thickness(0, 16, 0, 0), Child = contenuto },
    };

    static TextBlock Capitolo(string t) => Tema.T(t, 16, grassetto: true, margine: new Thickness(0, 14, 0, 4));
    static TextBlock Paragrafo(string t) => Tema.T(t, 14, margine: new Thickness(0, 2, 0, 4));

    static UIElement ComeSiUsa() => Tema.Colonna(
        Capitolo("1. Dai un file da trascrivere"),
        Paragrafo("• Trascinalo sulla finestra, oppure premi \"Scegli file…\"."),
        Paragrafo("• Da Esplora file: tasto destro sul file → Invia a → TapTranscriber PC. Su Windows 11 c'è anche \"Trascrivi con TapTranscriber\" sotto \"Mostra altre opzioni\"."),
        Paragrafo("• Vanno bene audio e video: mp3, m4a, wav, ogg/opus (vocali di WhatsApp e Telegram), mp4, mov, wma e altri."),
        Capitolo("2. La coda lavora da sola"),
        Paragrafo("I file grandi vengono divisi in pezzi da circa 5 minuti, tagliati nei silenzi, e il testo viene rimesso insieme. " +
                  "Se finisce la quota gratuita di un servizio si passa al successivo; se è finita su tutti, il file resta in coda e riparte da solo all'ora indicata."),
        Paragrafo("Chiudendo la finestra l'app continua in sottofondo (icona vicino all'orologio) e ti avvisa quando una trascrizione è pronta."),
        Capitolo("3. Nell'Archivio"),
        Paragrafo("Ogni trascrizione ha quattro schede: Trascrizione (tocca un orario per riascoltare quel punto), Riassunto, Riscritto (verbale, mail o testo pulito) e Attività (chi fa cosa, entro quando)."),
        Paragrafo("Con \"Esporta\" salvi in Word (.docx), testo (.txt), Markdown (.md) o sottotitoli (.srt)."),
        Capitolo("Consiglio"),
        Paragrafo("Riassunti e attività li scrive un modello di intelligenza artificiale: sono comodi ma possono sbagliare. Per le cose importanti controlla sempre la trascrizione."));

    static UIElement Chiavi(FinestraPrincipale f)
    {
        var p = Tema.Colonna(Paragrafo("Le chiavi sono gratuite e restano solo su questo PC, cifrate. Ne basta una: più ne aggiungi, più ore al giorno puoi trascrivere."));
        foreach (var s in Servizi.Tutti)
        {
            var passi = Tema.Colonna(Tema.Riga(Tema.T(s.Nome, 16, grassetto: true), Tema.TagPrivacy(s.Privacy)), Tema.Piccolo(s.Descrizione));
            var link = Tema.Collegamento($"1. Apri {new Uri(s.SitoChiavi).Host} ↗", () => Tema.ApriSito(s.SitoChiavi));
            link.Margin = new Thickness(0, 8, 0, 2);
            passi.Children.Add(link);
            for (var i = 0; i < s.PassiGuida.Length; i++) passi.Children.Add(Paragrafo($"{i + 2}. {s.PassiGuida[i]}"));
            p.Children.Add(Tema.Scheda(passi));
        }
        var vai = Tema.Bottone("Inserisci le chiavi", () => f.Vai(Sezione.Impostazioni), primario: true);
        vai.HorizontalAlignment = HorizontalAlignment.Left;
        vai.Margin = new Thickness(0, 4, 0, 0);
        p.Children.Add(vai);
        return p;
    }

    public static UIElement Privacy() => Tema.Colonna(
        Capitolo("Cosa resta sul PC"),
        Paragrafo("• Le chiavi: cifrate con la protezione di Windows, le può leggere solo il tuo utente. Non finiscono in file in giro né su GitHub."),
        Paragrafo("• L'archivio (testi e audio ridotto): cifrato, in una cartella tua. Lo elimini quando vuoi, una voce alla volta o tutto."),
        Paragrafo("• TapTranscriber PC non ha un server suo e non raccoglie statistiche."),
        Capitolo("Cosa esce dal PC"),
        Paragrafo("L'audio da trascrivere e il testo da riassumere vanno direttamente al servizio in uso, che lo elabora e risponde:"),
        Tema.Riga(Tema.TagPrivacy(TapTranscriberPC.Privacy.NonAddestra), Tema.T("  i dati non servono a migliorare i loro modelli (Groq, Cloudflare)")),
        Tema.Riga(Tema.TagPrivacy(TapTranscriberPC.Privacy.AddestramentoSpento), Tema.T("  lo farebbe, ma lo spegni nel loro pannello (Mistral)")),
        Tema.Riga(Tema.TagPrivacy(TapTranscriberPC.Privacy.Addestra), Tema.T("  nel piano gratuito usa i dati (Gemini): resta spento se non lo accendi tu")),
        Paragrafo(""),
        Paragrafo("Gli aggiornamenti si leggono da GitHub in sola lettura: l'app non invia nulla di tuo."),
        Capitolo("Riunioni con altre persone"),
        Paragrafo("Se registri o trascrivi una riunione, avvisa i partecipanti: per la legge sulla privacy (GDPR) devono saperlo."));

    static UIElement Domande() => Tema.Colonna(
        Capitolo("Quanto costa?"),
        Paragrafo("Niente: l'app è gratuita e usa solo i piani gratuiti dei servizi. Nessuna carta di credito."),
        Capitolo("Cosa succede quando finisce la quota gratuita?"),
        Paragrafo("Si passa al servizio successivo. Se è finita su tutti, i file restano in coda e ripartono da soli quando la quota si rinnova (di solito entro un'ora, o il giorno dopo)."),
        Capitolo("Funziona senza Internet?"),
        Paragrafo("No: la trascrizione la fanno i servizi online. Senza rete i file aspettano in coda."),
        Capitolo("Riconosce chi parla?"),
        Paragrafo("No, il testo è unico. Il riassunto e le attività cercano comunque di capire i nomi quando vengono detti."),
        Capitolo("Dove sono i miei file?"),
        Paragrafo($"In {Percorsi.Dati}. Il file originale non viene mai modificato né spostato."),
        Capitolo("Come lo disinstallo?"),
        Paragrafo("Impostazioni di Windows → App → TapTranscriber PC → Disinstalla. \"Invia a\" e il menu del tasto destro spariscono da soli. L'archivio resta: se vuoi, eliminalo prima dall'app."));
}

/// <summary>Servizi e chiavi, ordine, opzioni, aggiornamenti.</summary>
sealed class PaginaImpostazioni : Pagina
{
    readonly FinestraPrincipale finestra;
    readonly StackPanel servizi = new();

    public PaginaImpostazioni(FinestraPrincipale f)
    {
        finestra = f;
        var imp = Impostazioni.Correnti;
        Corpo.Children.Add(Tema.Titolo("Impostazioni"));
        Corpo.Children.Add(Tema.Sotto("Chiavi, ordine dei servizi, archivio, aggiornamenti."));
        Corpo.Children.Add(servizi);
        Ricostruisci();

        var lingua = new ComboBox { MinWidth = 220, VerticalAlignment = VerticalAlignment.Center };
        lingua.Items.Add("Italiano");
        lingua.Items.Add("Riconosci da solo");
        lingua.SelectedIndex = imp.Lingua == "it" ? 0 : 1;
        lingua.SelectionChanged += (_, _) =>
        {
            imp.Lingua = lingua.SelectedIndex == 0 ? "it" : "";
            imp.Salva();
        };

        Corpo.Children.Add(Tema.T("Generali", 16, grassetto: true, margine: new Thickness(0, 14, 0, 6)));
        Corpo.Children.Add(Tema.Scheda(Tema.Colonna(
            Tema.RigaLarga(Tema.Colonna(Tema.T("Lingua dell'audio", grassetto: true), Tema.Piccolo("In italiano è più preciso")), lingua),
            Tema.Separatore(),
            Tema.Spunta("Sistema la punteggiatura", imp.PunteggiaturaAutomatica, v => { imp.PunteggiaturaAutomatica = v; imp.Salva(); },
                "Dopo ogni pezzo un servizio per il testo rimette punti, virgole e paragrafi (le parole non cambiano)"),
            Tema.Spunta("Riassunto e attività automatici", imp.RiassuntoAutomatico, v => { imp.RiassuntoAutomatico = v; imp.Salva(); },
                "Pronti appena finisce la trascrizione; altrimenti li crei tu dall'archivio"),
            Tema.Spunta("Conserva l'audio ridotto nell'archivio", imp.ConservaAudio, v => { imp.ConservaAudio = v; imp.Salva(); },
                "Per riascoltare; circa 11 MB per ora di audio, cifrato"),
            Tema.Separatore(),
            Tema.Spunta("Lavora in sottofondo", imp.Sottofondo, v => { imp.Sottofondo = v; imp.Salva(); },
                "Chiudendo la finestra la coda continua (icona vicino all'orologio)"),
            Tema.Spunta("Avvia con Windows", imp.AvvioConWindows, v => { imp.AvvioConWindows = v; imp.Salva(); Esegui(() => IntegrazioneWindows.AvvioConWindows(v)); },
                "Utile se lasci file in coda per la quota finita"),
            Tema.Spunta("\"Invia a → TapTranscriber PC\"", imp.InviaA, v => { imp.InviaA = v; imp.Salva(); Esegui(() => IntegrazioneWindows.InviaA(v)); },
                "Tasto destro su audio o video"),
            Tema.Spunta("\"Trascrivi con TapTranscriber\" nel menu del tasto destro", imp.MenuTastoDestro,
                v => { imp.MenuTastoDestro = v; imp.Salva(); Esegui(() => IntegrazioneWindows.MenuTastoDestro(v)); },
                "Su Windows 11 compare sotto \"Mostra altre opzioni\""))));

        var ultimo = imp.UltimoControlloAggiornamenti == default ? "mai" : Tempo.Data(imp.UltimoControlloAggiornamenti);
        Corpo.Children.Add(Tema.T("Altro", 16, grassetto: true, margine: new Thickness(0, 14, 0, 6)));
        Corpo.Children.Add(Tema.Scheda(Tema.Colonna(
            Tema.RigaLarga(Tema.Colonna(Tema.T("Aggiornamenti", grassetto: true),
                    Tema.Piccolo($"Versione {Aggiornamenti.Installata.ToString(3)} · ultimo controllo {ultimo}")),
                Tema.Bottone("Controlla ora", ControllaOra)),
            Tema.Separatore(),
            Tema.RigaLarga(Tema.Colonna(Tema.T("Guida iniziale", grassetto: true), Tema.Piccolo("Rivedi i passi del primo avvio")),
                Tema.Bottone("Apri", () => { new GuidaIniziale { Owner = finestra }.ShowDialog(); Ricostruisci(); })),
            Tema.Separatore(),
            Tema.RigaLarga(Tema.Colonna(Tema.T("Cartella dei dati", grassetto: true), Tema.Piccolo(Percorsi.Dati)),
                Tema.Bottone("Apri", () => Process.Start("explorer.exe", Percorsi.Dati))))));
    }

    static void Esegui(Action a) => Task.Run(() =>
    {
        try { a(); }
        catch (Exception e) { Registro.Errore("Integrazione Windows", e); }
    });

    void Ricostruisci()
    {
        var imp = Impostazioni.Correnti;
        servizi.Children.Clear();

        servizi.Children.Add(Tema.T("Servizi per la trascrizione", 16, grassetto: true, margine: new Thickness(0, 0, 0, 2)));
        servizi.Children.Add(Tema.Piccolo("Si usa il primo pronto; se ha finito la quota si passa al successivo. Cambia l'ordine con le frecce."));
        var lista = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var ordine = imp.OrdineTrascrizione;
        for (var i = 0; i < ordine.Count; i++)
        {
            var s = Servizi.Trova(ordine[i]);
            if (s == null) continue;
            lista.Children.Add(RigaServizio(s, ordine, i, conChiave: true));
        }
        servizi.Children.Add(Tema.Scheda(lista, new Thickness(10, 6, 12, 6)));

        servizi.Children.Add(Tema.T("Servizi per riassunto, riscrittura e attività", 16, grassetto: true, margine: new Thickness(0, 14, 0, 2)));
        servizi.Children.Add(Tema.Piccolo("Mistral legge le riunioni lunghe in un colpo solo; gli altri le dividono in parti."));
        var lista2 = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var ordine2 = imp.OrdineTesto;
        for (var i = 0; i < ordine2.Count; i++)
        {
            var s = Servizi.Trova(ordine2[i]);
            if (s == null) continue;
            lista2.Children.Add(RigaServizio(s, ordine2, i, conChiave: false));
        }
        servizi.Children.Add(Tema.Scheda(lista2, new Thickness(10, 6, 12, 6)));
    }

    UIElement RigaServizio(Servizio s, List<string> ordine, int i, bool conChiave)
    {
        var imp = Impostazioni.Correnti;
        Button Freccia(string glifo, int verso)
        {
            var b = new Button
            {
                Content = Tema.Icona(glifo, 11),
                Width = 26,
                Height = 22,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 1, 0, 1),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Visibility = i + verso >= 0 && i + verso < ordine.Count ? Visibility.Visible : Visibility.Hidden,
                ToolTip = verso < 0 ? "Sposta su" : "Sposta giù",
            };
            b.Click += (_, _) =>
            {
                (ordine[i], ordine[i + verso]) = (ordine[i + verso], ordine[i]);
                imp.Salva();
                Ricostruisci();
            };
            return b;
        }

        var frecce = Tema.Colonna(Freccia("", -1), Freccia("", +1));
        frecce.Margin = new Thickness(0, 0, 10, 0);

        string stato;
        Brush colore;
        if (!s.Configurato) { stato = "Non impostata"; colore = Tema.Tenue; }
        else if (imp.Spenti.Contains(s.Id)) { stato = "Spento"; colore = Tema.Tenue; }
        else if (s is Mistral && !imp.MistralAddestramentoSpento) { stato = "Manca la conferma sull'addestramento"; colore = Tema.Arancio; }
        else
        {
            var k = s is Cloudflare ? Chiavi.Leggi("cloudflare.token") : Chiavi.Leggi(s.Id);
            stato = "✓ " + Chiavi.Mascherata(k);
            colore = Tema.Verde;
        }

        var info = s.SecondiAlGiorno is { } giorno && conChiave
            ? $"{s.Descrizione} · oggi {Tempo.Durata(imp.UsoDiOggi(s.Id))}"
            : s.Descrizione;
        var testo = Tema.Colonna(Tema.Riga(Tema.T(s.Nome, grassetto: true), Tema.TagPrivacy(s.Privacy)), Tema.Piccolo(info));

        var destra = new List<UIElement> { Tema.Piccolo(stato, colore) };
        if (conChiave)
        {
            destra.Add(Tema.Bottone(s.Configurato ? "Cambia" : "Inserisci", () =>
            {
                if (FinestraChiave.Apri(finestra, s)) Ricostruisci();
            }, piccolo: true));
            var acceso = new CheckBox
            {
                Content = Tema.T("Acceso"),
                IsChecked = !imp.Spenti.Contains(s.Id),
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            acceso.Checked += (_, _) => Accendi(s, true, acceso);
            acceso.Unchecked += (_, _) => Accendi(s, false, acceso);
            destra.Add(acceso);
        }
        foreach (var d in destra.OfType<FrameworkElement>()) d.VerticalAlignment = VerticalAlignment.Center;

        var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(frecce);
        var riga = Tema.RigaLarga(testo, Tema.Riga(destra.ToArray()));
        Grid.SetColumn(riga, 1);
        g.Children.Add(riga);
        return g;
    }

    void Accendi(Servizio s, bool acceso, CheckBox casella)
    {
        var imp = Impostazioni.Correnti;
        if (acceso && s.Privacy == Privacy.Addestra && imp.Spenti.Contains(s.Id) &&
            Tema.Chiedi(finestra, $"{s.Nome} nel piano gratuito può usare l'audio e i testi inviati per migliorare i suoi servizi.\n\nAccenderlo lo stesso?") != MessageBoxResult.Yes)
        {
            casella.IsChecked = false;
            return;
        }
        if (acceso) imp.Spenti.Remove(s.Id);
        else imp.Spenti.Add(s.Id);
        imp.Salva();
        if (acceso) Coda.RiprovaTutti();
        Dispatcher.BeginInvoke(Ricostruisci);
    }

    async void ControllaOra()
    {
        try
        {
            var novita = await Aggiornamenti.Novita();
            Impostazioni.Correnti.UltimoControlloAggiornamenti = DateTime.Now;
            Impostazioni.Correnti.Salva();
            if (novita.Count == 0) Tema.Avvisa(finestra, $"Hai già l'ultima versione ({Aggiornamenti.Installata.ToString(3)}).");
            else FinestraAggiornamento.Mostra(finestra, novita);
        }
        catch (Exception e)
        {
            Tema.Avvisa(finestra, $"Non riesco a controllare: sei connesso a Internet?\n\n{e.Message}");
        }
    }
}
