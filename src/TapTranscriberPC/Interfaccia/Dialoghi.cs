using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TapTranscriberPC;

/// <summary>Base dei dialoghi: contenuto in alto, pulsanti in una fascia in basso.</summary>
abstract class Dialogo : Window
{
    protected readonly StackPanel Contenuto = new() { Margin = new Thickness(24, 20, 24, 16) };
    protected readonly StackPanel Pulsanti = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    protected readonly StackPanel PulsantiSinistra = new() { Orientation = Orientation.Horizontal };

    protected Dialogo(Window? padre, string titolo, double larghezza = 520)
    {
        Title = titolo;
        Width = larghezza;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = padre == null;
        WindowStartupLocation = padre != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        if (padre is { IsVisible: true }) Owner = padre;
        Tema.Prepara(this);

        var fascia = new Border
        {
            Background = Tema.Nav,
            BorderBrush = Tema.Bordo,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(18, 12, 18, 12),
            Child = Tema.RigaLarga(PulsantiSinistra, Pulsanti),
        };
        var dock = new DockPanel();
        DockPanel.SetDock(fascia, Dock.Bottom);
        dock.Children.Add(fascia);
        dock.Children.Add(new ScrollViewer { Content = Contenuto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = 640 });
        Content = dock;
    }
}

/// <summary>Popup per inserire una chiave: campo nascosto, Incolla, prova della chiave prima di salvare.</summary>
sealed class FinestraChiave : Dialogo
{
    readonly Servizio s;
    readonly PasswordBox nascosta = new() { Padding = new Thickness(8, 6, 8, 6) };
    readonly TextBox visibile = new() { Padding = new Thickness(8, 6, 8, 6), Visibility = Visibility.Collapsed };
    readonly TextBox account = new() { Padding = new Thickness(8, 6, 8, 6) };
    readonly CheckBox spento = new() { Content = Tema.T("Fatto, l'ho spento"), Margin = new Thickness(0, 6, 0, 0) };
    readonly TextBlock errore = Tema.T("", 13, Tema.Rosso, margine: new Thickness(0, 10, 0, 0));
    readonly Button salva;
    bool salvata;

    public static bool Apri(Window? padre, Servizio s)
    {
        var f = new FinestraChiave(padre, s);
        f.ShowDialog();
        return f.salvata;
    }

    FinestraChiave(Window? padre, Servizio servizio) : base(padre, $"Chiave {servizio.Nome}")
    {
        s = servizio;
        var cloudflare = s is Cloudflare;
        var chiave = cloudflare ? Chiavi.Leggi("cloudflare.token") : Chiavi.Leggi(s.Id);
        nascosta.Password = chiave;
        visibile.Text = chiave;
        account.Text = Cloudflare.Account;

        Contenuto.Children.Add(Tema.Riga(Tema.T($"Chiave {s.Nome}", 18, grassetto: true), Tema.TagPrivacy(s.Privacy)));
        Contenuto.Children.Add(Tema.Piccolo(s.Descrizione));
        var sito = Tema.Collegamento($"Apri {new Uri(s.SitoChiavi).Host} per crearla ↗", () => Tema.ApriSito(s.SitoChiavi), 13);
        sito.Margin = new Thickness(0, 8, 0, 10);
        Contenuto.Children.Add(sito);

        if (cloudflare)
        {
            Contenuto.Children.Add(Tema.T("Account ID", 13, grassetto: true, margine: new Thickness(0, 0, 0, 4)));
            Contenuto.Children.Add(Tema.RigaLarga(account, Tema.Bottone("Incolla", () => Incolla(account))));
            Contenuto.Children.Add(Tema.T("Token API", 13, grassetto: true, margine: new Thickness(0, 10, 0, 4)));
        }

        var campo = new Grid();
        campo.Children.Add(nascosta);
        campo.Children.Add(visibile);
        var mostra = new CheckBox { Content = Tema.T("Mostra"), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        mostra.Checked += (_, _) =>
        {
            visibile.Text = nascosta.Password;
            visibile.Visibility = Visibility.Visible;
            nascosta.Visibility = Visibility.Collapsed;
        };
        mostra.Unchecked += (_, _) =>
        {
            nascosta.Password = visibile.Text;
            nascosta.Visibility = Visibility.Visible;
            visibile.Visibility = Visibility.Collapsed;
        };
        Contenuto.Children.Add(Tema.RigaLarga(campo, mostra, Tema.Bottone("Incolla", IncollaChiave)));

        if (s is Mistral)
        {
            spento.IsChecked = Impostazioni.Correnti.MistralAddestramentoSpento;
            var box = Tema.Colonna(
                Tema.T("Prima spegni l'addestramento", 13, Tema.Arancio, grassetto: true),
                Tema.Piccolo("Nel piano gratuito Mistral userebbe i dati per addestrare i modelli. Si spegne in un attimo:", Tema.Testo),
                Tema.Collegamento("1. Apri admin.mistral.ai → Privacy ↗", () => Tema.ApriSito("https://admin.mistral.ai/organization/privacy"), 13),
                Tema.Piccolo("2. Disattiva l'uso dei dati per l'addestramento e conferma.", Tema.Testo),
                spento);
            var b = Tema.Scheda(box, sfondo: Tema.ArancioT);
            b.Margin = new Thickness(0, 14, 0, 0);
            Contenuto.Children.Add(b);
        }

        var passi = Tema.Colonna(Tema.T("Come si crea (gratis)", 13, grassetto: true));
        for (var i = 0; i < s.PassiGuida.Length; i++) passi.Children.Add(Tema.Piccolo($"{i + 1}. {s.PassiGuida[i]}", Tema.Testo));
        var riquadro = Tema.Scheda(passi, sfondo: Tema.ViolaTenue);
        riquadro.Margin = new Thickness(0, 14, 0, 0);
        Contenuto.Children.Add(riquadro);
        Contenuto.Children.Add(errore);

        if (s.Configurato)
            PulsantiSinistra.Children.Add(Tema.Bottone("Elimina", Elimina, rosso: true));
        Pulsanti.Children.Add(Tema.Bottone("Annulla", Close));
        salva = Tema.Bottone("Salva", Salva, primario: true);
        Pulsanti.Children.Add(salva);
        Loaded += (_, _) => (cloudflare && account.Text.Length == 0 ? (Control)account : nascosta).Focus();
    }

    string Chiave => (visibile.Visibility == Visibility.Visible ? visibile.Text : nascosta.Password).Trim();

    void IncollaChiave()
    {
        var t = Appunti();
        if (t == null) return;
        nascosta.Password = t;
        visibile.Text = t;
    }

    void Incolla(TextBox box)
    {
        var t = Appunti();
        if (t != null) box.Text = t;
    }

    string? Appunti()
    {
        try
        {
            var t = Clipboard.GetText().Trim();
            if (t.Length > 0) return t;
        }
        catch { /* appunti occupati */ }
        errore.Text = "Non c'è niente di copiato negli appunti.";
        return null;
    }

    void Elimina()
    {
        if (Tema.Chiedi(this, $"Eliminare la chiave {s.Nome}?\nPotrai inserirla di nuovo quando vuoi.") != MessageBoxResult.Yes) return;
        if (s is Cloudflare)
        {
            Chiavi.Scrivi("cloudflare.token", "");
            Chiavi.Scrivi("cloudflare.account", "");
        }
        else Chiavi.Scrivi(s.Id, "");
        salvata = true;
        Close();
    }

    async void Salva()
    {
        errore.Foreground = Tema.Rosso;
        errore.Text = "";
        if (Chiave.Length == 0 || (s is Cloudflare && account.Text.Trim().Length == 0))
        {
            errore.Text = s is Cloudflare ? "Servono sia l'Account ID sia il token." : "Incolla prima la chiave.";
            return;
        }
        if (s is Mistral && spento.IsChecked != true)
        {
            errore.Text = "Spunta \"Fatto, l'ho spento\" dopo aver disattivato l'addestramento nel pannello di Mistral.";
            return;
        }

        // Si scrive, si prova; se la chiave è sbagliata si torna a quella di prima
        var nomi = s is Cloudflare ? new[] { "cloudflare.account", "cloudflare.token" } : [s.Id];
        var prima = nomi.Select(Chiavi.Leggi).ToArray();
        if (s is Cloudflare)
        {
            Chiavi.Scrivi("cloudflare.account", account.Text);
            Chiavi.Scrivi("cloudflare.token", Chiave);
        }
        else Chiavi.Scrivi(s.Id, Chiave);

        salva.IsEnabled = false;
        errore.Foreground = Tema.Tenue;
        errore.Text = "Controllo la chiave…";
        try
        {
            await s.Prova(CancellationToken.None);
        }
        catch (ErroreServizio e) when (e.ChiaveNonValida || e.Codice is 400 or 404)
        {
            for (var i = 0; i < nomi.Length; i++) Chiavi.Scrivi(nomi[i], prima[i]);
            errore.Foreground = Tema.Rosso;
            errore.Text = "La chiave non funziona: controlla di averla copiata tutta.\n" + e.Message;
            salva.IsEnabled = true;
            return;
        }
        catch (ErroreServizio e)
        {
            // Rete assente o servizio giù: si tiene la chiave, si proverà quando serve
            Registro.Scrivi("Prova chiave non conclusa: " + e.Message);
        }
        if (s is Mistral)
        {
            Impostazioni.Correnti.MistralAddestramentoSpento = true;
            Impostazioni.Correnti.Salva();
        }
        Coda.RiprovaTutti();
        salvata = true;
        Close();
    }
}

/// <summary>"È uscita la versione X": novità e tre scelte.</summary>
sealed class FinestraAggiornamento : Dialogo
{
    static FinestraAggiornamento? aperta;
    readonly List<Rilascio> novita;
    readonly ProgressBar barra = new() { Height = 6, Minimum = 0, Maximum = 1, Foreground = Tema.Viola, Margin = new Thickness(0, 6, 0, 6) };
    readonly TextBlock stato = Tema.Piccolo("");

    public static void Mostra(Window? padre, List<Rilascio> novita)
    {
        if (aperta != null)
        {
            aperta.Activate();
            return;
        }
        aperta = new FinestraAggiornamento(padre, novita);
        aperta.Closed += (_, _) => aperta = null;
        aperta.Show();
    }

    FinestraAggiornamento(Window? padre, List<Rilascio> elenco) : base(padre, "Aggiornamento", 600)
    {
        novita = elenco;
        Topmost = padre == null;
        var ultima = novita[0];
        Contenuto.Children.Add(Tema.T($"È uscita la versione {ultima.Versione.ToString(3)}", 20, grassetto: true));
        var mb = ultima.Dimensione > 0 ? $" · {Tempo.Dimensione(ultima.Dimensione)} da scaricare" : "";
        Contenuto.Children.Add(Tema.Piccolo($"Hai la {Aggiornamenti.Installata.ToString(3)}{mb}"));

        var note = new StackPanel();
        foreach (var r in novita)
        {
            note.Children.Add(Tema.Riga(Tema.T(r.Versione.ToString(3), grassetto: true),
                Tema.Piccolo("  · " + r.Data.ToString("d MMM yyyy", Tempo.Cultura))));
            var testo = r.Note.Length > 0 ? r.Note.Replace("\r", "") : "Miglioramenti e correzioni.";
            foreach (var riga in testo.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0))
            {
                var mostra = riga.StartsWith('#') ? riga.Trim('#', ' ') : "• " + riga.TrimStart('-', '*', '•', ' ');
                note.Children.Add(Tema.T(mostra, 13.5, margine: new Thickness(8, 1, 0, 1)));
            }
            note.Children.Add(new Border { Height = 10 });
        }
        var scheda = Tema.Scheda(new ScrollViewer { Content = note, MaxHeight = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        scheda.Margin = new Thickness(0, 12, 0, 0);
        Contenuto.Children.Add(scheda);
        barra.Visibility = Visibility.Collapsed;
        Contenuto.Children.Add(barra);
        Contenuto.Children.Add(stato);

        PulsantiSinistra.Children.Add(Tema.Bottone("Non aggiornare a questa versione", () =>
        {
            Impostazioni.Correnti.VersioneSaltata = ultima.Versione.ToString(3);
            Impostazioni.Correnti.Salva();
            Close();
        }));
        Pulsanti.Children.Add(Tema.Bottone("Chiedimelo la prossima volta", Close));
        Pulsanti.Children.Add(Tema.Bottone("Aggiorna ora", Aggiorna, primario: true));
    }

    async void Aggiorna()
    {
        foreach (var b in Pulsanti.Children.OfType<Button>().Concat(PulsantiSinistra.Children.OfType<Button>())) b.IsEnabled = false;
        barra.Visibility = Visibility.Visible;
        stato.Text = "Scarico l'aggiornamento…";
        try
        {
            var setup = await Aggiornamenti.Scarica(novita[0], p => Dispatcher.BeginInvoke(() => barra.Value = p), CancellationToken.None);
            stato.Text = "Installo e riapro TapTranscriber PC…";
            Coda.Ferma();
            Aggiornamenti.Installa(setup);
            App.Current.Esci();
        }
        catch (Exception e)
        {
            Registro.Errore("Aggiornamento", e);
            stato.Foreground = Tema.Rosso;
            stato.Text = "Aggiornamento non riuscito: " + e.Message;
            foreach (var b in Pulsanti.Children.OfType<Button>().Concat(PulsantiSinistra.Children.OfType<Button>())) b.IsEnabled = true;
        }
    }
}

/// <summary>Cosa includere nel file esportato.</summary>
sealed class FinestraEsporta : Dialogo
{
    SceltaEsportazione? scelta;

    public static SceltaEsportazione? Chiedi(Window padre, Voce v, string stile)
    {
        var f = new FinestraEsporta(padre, v, stile);
        f.ShowDialog();
        return f.scelta;
    }

    FinestraEsporta(Window padre, Voce v, string stile) : base(padre, "Esporta", 440)
    {
        Contenuto.Children.Add(Tema.T("Cosa includere", 18, grassetto: true, margine: new Thickness(0, 0, 0, 10)));
        var riassunto = Casella("Riassunto", v.Riassunto != null);
        var attivita = Casella("Cose da fare", v.Attivita is { Count: > 0 });
        var stileRiscritto = v.Riscritti.ContainsKey(stile) ? stile : v.Riscritti.Keys.FirstOrDefault();
        var riscritto = Casella(stileRiscritto != null ? $"Testo riscritto ({stileRiscritto})" : "Testo riscritto", stileRiscritto != null, false);
        var trascrizione = Casella("Trascrizione completa", true);
        Contenuto.Children.Add(Tema.Piccolo("Nei sottotitoli (.srt) c'è sempre e solo la trascrizione con i tempi."));

        Pulsanti.Children.Add(Tema.Bottone("Annulla", Close));
        Pulsanti.Children.Add(Tema.Bottone("Scegli dove salvare…", () =>
        {
            scelta = new SceltaEsportazione
            {
                Riassunto = riassunto.IsChecked == true,
                Attivita = attivita.IsChecked == true,
                Riscritto = riscritto.IsChecked == true ? stileRiscritto : null,
                Trascrizione = trascrizione.IsChecked == true,
            };
            Close();
        }, primario: true));
    }

    CheckBox Casella(string testo, bool disponibile, bool spuntata = true)
    {
        var c = new CheckBox
        {
            Content = Tema.T(disponibile ? testo : testo + " (non c'è ancora)", colore: disponibile ? null : Tema.Tenue),
            IsChecked = disponibile && spuntata,
            IsEnabled = disponibile,
            Margin = new Thickness(0, 4, 0, 4),
        };
        Contenuto.Children.Add(c);
        return c;
    }
}

/// <summary>Piccola richiesta di testo (per rinominare).</summary>
sealed class FinestraTesto : Dialogo
{
    readonly TextBox box = new() { Padding = new Thickness(8, 6, 8, 6) };
    string? risultato;

    public static string? Chiedi(Window padre, string titolo, string domanda, string valore)
    {
        var f = new FinestraTesto(padre, titolo, domanda, valore);
        f.ShowDialog();
        return f.risultato;
    }

    FinestraTesto(Window padre, string titolo, string domanda, string valore) : base(padre, titolo, 440)
    {
        Contenuto.Children.Add(Tema.T(domanda, margine: new Thickness(0, 0, 0, 8)));
        box.Text = valore;
        Contenuto.Children.Add(box);
        Pulsanti.Children.Add(Tema.Bottone("Annulla", Close));
        var ok = Tema.Bottone("OK", () =>
        {
            risultato = box.Text;
            Close();
        }, primario: true);
        ok.IsDefault = true;
        Pulsanti.Children.Add(ok);
        Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
    }
}
