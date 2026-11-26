using System.Windows;
using System.Windows.Controls;

namespace TapTranscriberPC;

/// <summary>Primo avvio in 4 passi: benvenuto, privacy, chiavi, ultime scelte.</summary>
sealed class GuidaIniziale : Window
{
    int passo;
    readonly StackPanel corpo = new() { Margin = new Thickness(34, 24, 34, 10) };
    readonly StackPanel indicatori = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
    readonly Border[] tacche = new Border[4];
    readonly StackPanel sinistra = new() { Orientation = Orientation.Horizontal };
    readonly StackPanel destra = new() { Orientation = Orientation.Horizontal };

    public GuidaIniziale()
    {
        Title = "Benvenuto in TapTranscriber PC";
        Width = 760;
        Height = 700;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Tema.Prepara(this);

        var g = new Grid();
        for (var i = 0; i < 4; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tacche[i] = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(i == 0 ? 0 : 6, 0, 0, 0) };
            Grid.SetColumn(tacche[i], i);
            g.Children.Add(tacche[i]);
        }
        var testa = new Border { Margin = new Thickness(34, 26, 34, 0), Child = g };

        var piede = new Border
        {
            Background = Tema.Nav,
            BorderBrush = Tema.Bordo,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24, 12, 24, 12),
            Child = Tema.RigaLarga(sinistra, destra),
        };
        var dock = new DockPanel();
        DockPanel.SetDock(testa, Dock.Top);
        DockPanel.SetDock(piede, Dock.Bottom);
        dock.Children.Add(testa);
        dock.Children.Add(piede);
        dock.Children.Add(new ScrollViewer { Content = corpo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        Content = dock;
        Mostra();
    }

    void Mostra()
    {
        for (var i = 0; i < 4; i++) tacche[i].Background = i <= passo ? Tema.Viola : Tema.Bordo;
        corpo.Children.Clear();
        sinistra.Children.Clear();
        destra.Children.Clear();
        if (passo > 0) sinistra.Children.Add(Tema.Bottone("← Indietro", () => { passo--; Mostra(); }));
        else sinistra.Children.Add(Tema.Piccolo($"Versione {Aggiornamenti.Installata.ToString(3)}"));

        switch (passo)
        {
            case 0: Benvenuto(); break;
            case 1: Privacy(); break;
            case 2: Chiavi(); break;
            default: Scelte(); break;
        }
    }

    void Avanti(string testo = "Avanti →") =>
        destra.Children.Add(Tema.Bottone(testo, () => { passo++; Mostra(); }, primario: true));

    static UIElement Punto(string glifo, string titolo, string testo) =>
        Tema.Scheda(Ordina(Tema.RigaLarga(Tema.Quadrato(glifo), Tema.Colonna(Tema.T(titolo, grassetto: true), Tema.Piccolo(testo)))));

    /// <summary>Nella RigaLarga l'icona deve stare a sinistra: la sposto in colonna 0 e il testo in colonna 1.</summary>
    static Grid Ordina(Grid g)
    {
        g.ColumnDefinitions[0].Width = GridLength.Auto;
        g.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
        return g;
    }

    void Benvenuto()
    {
        corpo.Children.Add(Tema.Titolo("Benvenuto in TapTranscriber PC"));
        corpo.Children.Add(Tema.Sotto("Trascrive riunioni, vocali e video. Poi li riassume, li riscrive in bella e tira fuori l'elenco delle cose da fare."));
        corpo.Children.Add(Punto("", "Trascrivi", "Audio e video, anche di ore: se il file è grande lo divide da solo e rimette insieme il testo."));
        corpo.Children.Add(Punto("", "Riassumi, riscrivi, attività", "Riassunto, verbale pulito ed elenco finale \"chi fa cosa, entro quando\"."));
        corpo.Children.Add(Punto("", "Dal tasto destro", "Su un file: Invia a → TapTranscriber PC. Il risultato lo trovi nell'Archivio."));
        corpo.Children.Add(Punto("", "Gratis", "Usa i piani gratuiti di servizi esterni. Ti guido io a creare le chiavi: ci vogliono 5 minuti."));
        Avanti();
    }

    void Privacy()
    {
        corpo.Children.Add(Tema.Titolo("Dove vanno i tuoi dati"));
        corpo.Children.Add(Tema.Sotto("TapTranscriber PC non ha un server suo: parla direttamente con i servizi che scegli tu."));
        corpo.Children.Add(PaginaGuida.Privacy());
        Avanti("Ho capito, avanti →");
    }

    void Chiavi()
    {
        corpo.Children.Add(Tema.Titolo("Crea le chiavi gratuite"));
        corpo.Children.Add(Tema.Sotto("Ne basta una (Groq è la più comoda). Più ne aggiungi, più ore al giorno puoi trascrivere."));
        foreach (var s in Servizi.Tutti)
        {
            string stato;
            if (!s.Configurato) stato = "Non impostata";
            else if (s is Cloudflare) stato = "✓ " + TapTranscriberPC.Chiavi.Mascherata(TapTranscriberPC.Chiavi.Leggi("cloudflare.token"));
            else stato = "✓ " + TapTranscriberPC.Chiavi.Mascherata(TapTranscriberPC.Chiavi.Leggi(s.Id));
            var testo = Tema.Colonna(Tema.Riga(Tema.T(s.Nome, grassetto: true), Tema.TagPrivacy(s.Privacy),
                    s is Groq ? Tema.Tag("consigliato", Tema.TipoTag.Viola) : new Border()),
                Tema.Piccolo(s.Descrizione));
            var etichetta = Tema.Piccolo(stato, s.Configurato ? Tema.Verde : Tema.Tenue);
            etichetta.VerticalAlignment = VerticalAlignment.Center;
            corpo.Children.Add(Tema.Scheda(Tema.RigaLarga(testo, etichetta,
                Tema.Bottone(s.Configurato ? "Cambia" : "Inserisci", () =>
                {
                    if (FinestraChiave.Apri(this, s)) Mostra();
                }, piccolo: true))));
        }
        corpo.Children.Add(Tema.Piccolo("Ogni finestra \"Inserisci\" ha il collegamento al sito e i passi da seguire."));
        if (!Servizi.AlmenoUnoPronto)
            destra.Children.Add(Tema.Bottone("Lo faccio dopo", () => { passo++; Mostra(); }));
        Avanti();
    }

    void Scelte()
    {
        var imp = Impostazioni.Correnti;
        corpo.Children.Add(Tema.Titolo("Ultime scelte"));
        corpo.Children.Add(Tema.Sotto("Le puoi cambiare quando vuoi dalle Impostazioni."));
        var lingua = new ComboBox { MinWidth = 200 };
        lingua.Items.Add("Italiano");
        lingua.Items.Add("Riconosci da solo");
        lingua.SelectedIndex = imp.Lingua == "it" ? 0 : 1;
        lingua.SelectionChanged += (_, _) => imp.Lingua = lingua.SelectedIndex == 0 ? "it" : "";
        corpo.Children.Add(Tema.Scheda(Tema.Colonna(
            Tema.Spunta("\"Invia a → TapTranscriber PC\"", imp.InviaA, v => imp.InviaA = v, "Tasto destro su audio o video"),
            Tema.Spunta("\"Trascrivi con TapTranscriber\" nel menu", imp.MenuTastoDestro, v => imp.MenuTastoDestro = v,
                "Su Windows 11 compare sotto \"Mostra altre opzioni\""),
            Tema.Spunta("Lavora in sottofondo", imp.Sottofondo, v => imp.Sottofondo = v,
                "Icona vicino all'orologio: la coda continua anche a finestra chiusa"),
            Tema.Spunta("Avvia con Windows", imp.AvvioConWindows, v => imp.AvvioConWindows = v,
                "Utile se lasci file in coda per la quota finita"),
            Tema.Separatore(),
            Tema.RigaLarga(Tema.T("Lingua dell'audio", grassetto: true), lingua))));
        destra.Children.Add(Tema.Bottone("Inizia", () =>
        {
            imp.PrimoAvvioFatto = true;
            imp.Salva();
            Task.Run(IntegrazioneWindows.Applica);
            Close();
        }, primario: true));
    }
}
