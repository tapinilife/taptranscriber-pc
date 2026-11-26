using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace TapTranscriberPC;

/// <summary>Una trascrizione aperta: audio, Trascrizione, Riassunto, Riscritto, Attività, esportazione.</summary>
sealed class PaginaVoce : Pagina
{
    readonly Voce v;
    readonly FinestraPrincipale finestra;
    readonly TabControl schede = new() { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(0, 12, 0, 0) };
    readonly TextBlock titolo;
    CancellationTokenSource? annulla;

    // lettore
    Lettore? lettore;
    readonly Button suona = new() { Width = 34, Height = 34, Padding = new Thickness(0), Background = Tema.Viola, Foreground = Brushes.White, BorderThickness = new Thickness(0) };
    readonly Slider barra = new() { Minimum = 0, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
    readonly TextBlock tempo = Tema.Piccolo("00:00");
    readonly DispatcherTimer orologio = new() { Interval = TimeSpan.FromMilliseconds(250) };
    bool trascino;

    // schede
    string stileScelto;
    readonly StackPanel attivita = new();

    public PaginaVoce(Voce voce, FinestraPrincipale f) : base(scorre: false)
    {
        v = voce;
        finestra = f;
        stileScelto = v.Riscritti.Keys.FirstOrDefault() ?? "Verbale";

        var indietro = Tema.Collegamento("← Archivio", () => finestra.Vai(Sezione.Archivio), 13);
        titolo = Tema.Titolo(v.Nome);
        var rinomina = new Button
        {
            Content = Tema.Icona("", 13, Tema.Tenue),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6),
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Rinomina",
        };
        rinomina.Click += (_, _) => Rinomina();
        var servizi = v.Servizi.Select(id => Servizi.Trova(id)?.Nome ?? id);
        var info = Tema.Piccolo($"{v.Data.ToString("d MMM yyyy, HH:mm", Tempo.Cultura)} · {Tempo.Durata(v.Durata)} · {string.Join(" + ", servizi)} · da {v.FileOrigine}");
        info.TextTrimming = TextTrimming.CharacterEllipsis;
        info.TextWrapping = TextWrapping.NoWrap;
        info.ToolTip = v.FileOrigine;

        var intestazione = Tema.RigaLarga(
            Tema.Colonna(indietro, Tema.Riga(titolo, rinomina), info),
            Tema.Bottone("Copia", Copia), Tema.Bottone("Esporta…", Esporta, primario: true));

        schede.Items.Add(new TabItem { Header = "Trascrizione", Content = SchedaTrascrizione() });
        schede.Items.Add(new TabItem { Header = "Riassunto", Content = SchedaTesto("Riassunto") });
        schede.Items.Add(new TabItem { Header = "Riscritto", Content = SchedaTesto("Riscritto") });
        schede.Items.Add(new TabItem { Header = "Attività", Content = SchedaAttivita() });

        var g = new Grid { Margin = new Thickness(28, 18, 28, 20) };
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(intestazione);
        var lett = Lettore();
        Grid.SetRow(lett, 1);
        g.Children.Add(lett);
        Grid.SetRow(schede, 2);
        g.Children.Add(schede);
        Content = g;

        Unloaded += (_, _) =>
        {
            annulla?.Cancel();
            orologio.Stop();
            lettore?.Dispose();
            lettore = null;
        };
    }

    // ---------- lettore audio ----------

    UIElement Lettore()
    {
        if (v.Audio.Count == 0)
            return new Border { Margin = new Thickness(0, 12, 0, 0), Child = Tema.Piccolo("Audio non conservato per questa trascrizione.") };

        suona.Content = Tema.Icona("", 14, Brushes.White);
        suona.Click += async (_, _) => await SuonaOPausa();
        barra.Maximum = Math.Max(1, v.Durata);
        barra.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => trascino = true));
        barra.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) =>
        {
            trascino = false;
            lettore?.VaiA(barra.Value);
        }));
        barra.PreviewMouseLeftButtonUp += (_, _) => { if (!trascino) lettore?.VaiA(barra.Value); };
        tempo.Text = $"00:00 / {Tempo.Orario(v.Durata)}";
        orologio.Tick += (_, _) =>
        {
            if (lettore == null) return;
            if (!trascino) barra.Value = lettore.Posizione;
            tempo.Text = $"{Tempo.Orario(lettore.Posizione)} / {Tempo.Orario(lettore.Durata)}";
            suona.Content = Tema.Icona(lettore.InRiproduzione ? "" : "", 14, Brushes.White);
        };

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(suona);
        Grid.SetColumn(barra, 1);
        g.Children.Add(barra);
        tempo.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(tempo, 2);
        g.Children.Add(tempo);
        var s = Tema.Scheda(g, new Thickness(10, 8, 14, 8));
        s.Margin = new Thickness(0, 12, 0, 0);
        return s;
    }

    async Task<bool> PreparaLettore()
    {
        if (lettore != null) return true;
        if (v.Audio.Count == 0) return false;
        suona.IsEnabled = false;
        tempo.Text = "Preparo l'audio…";
        try
        {
            lettore = await Task.Run(() => new Lettore(Archivio.LeggiAudio(v).ToList()));
            barra.Maximum = Math.Max(1, lettore.Durata);
            orologio.Start();
            return true;
        }
        catch (Exception e)
        {
            Registro.Errore("Lettore", e);
            tempo.Text = "Audio non leggibile";
            return false;
        }
        finally
        {
            suona.IsEnabled = true;
        }
    }

    async Task SuonaOPausa()
    {
        if (!await PreparaLettore()) return;
        if (lettore!.InRiproduzione) lettore.Pausa();
        else lettore.Suona();
    }

    async void VaiA(double secondi)
    {
        if (!await PreparaLettore()) return;
        lettore!.VaiA(secondi);
        lettore.Suona();
    }

    // ---------- Trascrizione ----------

    UIElement SchedaTrascrizione()
    {
        var doc = new FlowDocument
        {
            FontFamily = Tema.Carattere,
            FontSize = 14.5,
            Foreground = Tema.Testo,
            PagePadding = new Thickness(18, 14, 18, 14),
            LineHeight = 22,
        };
        if (v.Parti.Count == 0) doc.Blocks.Add(new Paragraph(new Run("Nessun parlato riconosciuto in questo audio.")) { Foreground = Tema.Tenue });
        foreach (var p in v.Parti)
        {
            var primo = true;
            foreach (var paragrafo in p.Testo.Replace("\r", "").Split("\n", StringSplitOptions.RemoveEmptyEntries))
            {
                var par = new Paragraph { Margin = new Thickness(0, 0, 0, 10) };
                if (primo)
                {
                    var inizio = p.Inizio;
                    var link = new Hyperlink(new Run(Tempo.Orario(inizio)))
                    {
                        Foreground = Tema.Viola2,
                        FontSize = 12,
                        TextDecorations = null,
                        ToolTip = v.Audio.Count > 0 ? "Ascolta da qui" : null,
                    };
                    if (v.Audio.Count > 0) link.Click += (_, _) => VaiA(inizio);
                    par.Inlines.Add(link);
                    par.Inlines.Add(new Run("   "));
                    primo = false;
                }
                par.Inlines.Add(new Run(paragrafo.Trim()));
                doc.Blocks.Add(par);
            }
        }
        var lettoreTesto = new FlowDocumentScrollViewer
        {
            Document = doc,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            IsToolBarVisible = false,
        };
        return Riempi(Tema.Scheda(lettoreTesto, new Thickness(0)));
    }

    static Border Riempi(Border b)
    {
        b.Margin = new Thickness(0, 8, 0, 0);
        return b;
    }

    // ---------- Riassunto / Riscritto ----------

    UIElement SchedaTesto(string tipo)
    {
        var riscritto = tipo == "Riscritto";
        var area = new TextBox
        {
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            BorderThickness = new Thickness(0),
            Background = Tema.Pannello,
            Foreground = Tema.Testo,
            Padding = new Thickness(14, 12, 14, 12),
            FontSize = 14.5,
        };
        var stato = Tema.Piccolo("");
        stato.VerticalAlignment = VerticalAlignment.Center;
        stato.Margin = new Thickness(10, 0, 0, 0);
        var crea = Tema.Bottone("", null, primario: true, piccolo: true);
        crea.Margin = new Thickness(0);
        var salva = Tema.Bottone("Salva modifiche", null, piccolo: true);
        salva.Visibility = Visibility.Collapsed;
        var vuoto = Tema.Piccolo("");
        vuoto.Margin = new Thickness(16, 14, 16, 14);

        string? Attuale() => riscritto ? v.Riscritti.GetValueOrDefault(stileScelto) : v.Riassunto;
        string? Servizio() => riscritto ? v.ServiziRiscritti.GetValueOrDefault(stileScelto) : v.ServizioRiassunto;

        void Mostra()
        {
            var t = Attuale();
            area.Text = t ?? "";
            area.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
            vuoto.Visibility = t == null ? Visibility.Visible : Visibility.Collapsed;
            vuoto.Text = riscritto
                ? $"Il testo in stile \"{stileScelto}\" non c'è ancora: premi Crea."
                : "Il riassunto non c'è ancora: premi Crea.";
            crea.Content = t == null ? "Crea" : "Rifai";
            stato.Text = Servizio() is { } s ? $"Creato con {s}" : "";
            salva.Visibility = Visibility.Collapsed;
        }

        area.TextChanged += (_, _) =>
        {
            if (area.Visibility == Visibility.Visible && area.Text != (Attuale() ?? "")) salva.Visibility = Visibility.Visible;
        };
        salva.Click += (_, _) =>
        {
            if (riscritto) v.Riscritti[stileScelto] = area.Text;
            else v.Riassunto = area.Text;
            Archivio.Salva(v);
            salva.Visibility = Visibility.Collapsed;
        };
        crea.Click += async (_, _) =>
        {
            if (Attuale() != null && Tema.Chiedi(finestra, "Rifare il testo? Quello attuale (con eventuali modifiche) viene sostituito.") != MessageBoxResult.Yes)
                return;
            await Lavora(crea, stato, async ct =>
            {
                var testo = v.TestoCompleto;
                if (riscritto)
                {
                    var stile = stileScelto;
                    var (r, s) = await Elaboratore.Riscrivi(testo, stile, ct);
                    v.Riscritti[stile] = r;
                    v.ServiziRiscritti[stile] = s;
                }
                else
                {
                    (v.Riassunto, v.ServizioRiassunto) = await Elaboratore.Riassunto(testo, ct);
                }
                Archivio.Salva(v);
            });
            Mostra();
        };

        var barraAlta = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 8) };
        if (riscritto)
        {
            barraAlta.Children.Add(Tema.Piccolo("Stile:"));
            foreach (var stile in Elaboratore.Stili)
            {
                var b = new RadioButton
                {
                    Content = Tema.T(stile),
                    GroupName = "stile" + v.Id,
                    IsChecked = stile == stileScelto,
                    Margin = new Thickness(10, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                b.Checked += (_, _) =>
                {
                    stileScelto = stile;
                    Mostra();
                };
                barraAlta.Children.Add(b);
            }
            barraAlta.Children.Add(new Border { Width = 16 });
        }
        barraAlta.Children.Add(crea);
        barraAlta.Children.Add(stato);
        barraAlta.Children.Add(salva);

        var contenuto = new Grid();
        contenuto.Children.Add(area);
        contenuto.Children.Add(vuoto);
        var scheda = Tema.Scheda(contenuto, new Thickness(0));
        scheda.Margin = new Thickness(0);

        var g = new Grid();
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(barraAlta);
        Grid.SetRow(scheda, 1);
        g.Children.Add(scheda);
        Mostra();
        return g;
    }

    // ---------- Attività ----------

    UIElement SchedaAttivita()
    {
        var stato = Tema.Piccolo("");
        stato.VerticalAlignment = VerticalAlignment.Center;
        stato.Margin = new Thickness(10, 0, 0, 0);
        var crea = Tema.Bottone(v.Attivita == null ? "Crea" : "Rifai", null, primario: true, piccolo: true);
        crea.Margin = new Thickness(0);
        crea.Click += async (_, _) =>
        {
            await Lavora(crea, stato, async ct =>
            {
                (v.Attivita, v.ServizioAttivita) = await Elaboratore.ElencoAttivita(v.TestoConTempi(), ct);
                Archivio.Salva(v);
            });
            crea.Content = "Rifai";
            MostraAttivita(stato);
        };
        MostraAttivita(stato);
        var g = new Grid();
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 8), Children = { crea, stato } });
        var scorri = new ScrollViewer { Content = attivita, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var scheda = Tema.Scheda(scorri, new Thickness(14, 8, 14, 8));
        scheda.Margin = new Thickness(0);
        Grid.SetRow(scheda, 1);
        g.Children.Add(scheda);
        return g;
    }

    void MostraAttivita(TextBlock stato)
    {
        attivita.Children.Clear();
        stato.Text = v.ServizioAttivita is { } s ? $"Creato con {s}" : "";
        if (v.Attivita == null)
        {
            attivita.Children.Add(Tema.Piccolo("L'elenco non c'è ancora: premi Crea."));
            return;
        }
        if (v.Attivita.Count == 0)
        {
            attivita.Children.Add(Tema.Piccolo("Non ho trovato cose da fare in questa trascrizione."));
            return;
        }
        var g = new Grid();
        foreach (var l in new[] { 5.0, 2, 2, 1 })
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(l, GridUnitType.Star) });
        void Cella(UIElement e, int r, int c)
        {
            if (e is FrameworkElement fe) fe.Margin = new Thickness(6, 7, 6, 7);
            Grid.SetRow(e, r);
            Grid.SetColumn(e, c);
            g.Children.Add(e);
        }
        g.RowDefinitions.Add(new RowDefinition());
        string[] intest = ["Cosa", "Chi", "Entro", "Dove se ne parla"];
        for (var c = 0; c < 4; c++) Cella(Tema.T(intest[c], 12, Tema.Tenue, grassetto: true), 0, c);
        var r = 1;
        foreach (var a in v.Attivita)
        {
            g.RowDefinitions.Add(new RowDefinition());
            var linea = new Border { BorderBrush = Tema.Bordo, BorderThickness = new Thickness(0, 1, 0, 0) };
            Grid.SetRow(linea, r);
            Grid.SetColumnSpan(linea, 4);
            g.Children.Add(linea);
            Cella(Tema.T(a.Cosa), r, 0);
            Cella(Tema.T(a.Chi.Length > 0 ? a.Chi : "—", colore: a.Chi.Length > 0 ? null : Tema.Tenue), r, 1);
            Cella(Tema.T(a.Entro.Length > 0 ? a.Entro : "—", colore: a.Entro.Length > 0 ? null : Tema.Tenue), r, 2);
            if (a.Minuto.Length > 0 && v.Audio.Count > 0 && SecondiDa(a.Minuto) is { } sec)
                Cella(Tema.Collegamento(a.Minuto, () => VaiA(sec), 13), r, 3);
            else Cella(Tema.T(a.Minuto, 13, Tema.Tenue), r, 3);
            r++;
        }
        attivita.Children.Add(g);
    }

    static double? SecondiDa(string orario)
    {
        var parti = orario.Split(':');
        try
        {
            return parti.Length switch
            {
                2 => int.Parse(parti[0]) * 60 + int.Parse(parti[1]),
                3 => int.Parse(parti[0]) * 3600 + int.Parse(parti[1]) * 60 + int.Parse(parti[2]),
                _ => null,
            };
        }
        catch (FormatException) { return null; }
    }

    // ---------- operazioni ----------

    async Task Lavora(Button bottone, TextBlock stato, Func<CancellationToken, Task> operazione)
    {
        annulla?.Cancel();
        annulla = new CancellationTokenSource();
        bottone.IsEnabled = false;
        stato.Foreground = Tema.Tenue;
        stato.Text = "Ci lavoro… (per le riunioni lunghe può volerci qualche minuto)";
        try
        {
            await operazione(annulla.Token);
            stato.Text = "";
        }
        catch (OperationCanceledException) { }
        catch (QuotaFinita q)
        {
            stato.Foreground = Tema.Arancio;
            stato.Text = $"Quota gratuita finita su tutti i servizi per il testo: riprova dopo le {DateTime.Now + q.Attesa:HH:mm}.";
        }
        catch (ErroreServizio e)
        {
            stato.Foreground = Tema.Rosso;
            stato.Text = e.Message;
        }
        finally
        {
            bottone.IsEnabled = true;
        }
    }

    void Copia()
    {
        var testo = schede.SelectedIndex switch
        {
            1 => v.Riassunto,
            2 => v.Riscritti.GetValueOrDefault(stileScelto),
            3 => v.Attivita == null ? null : string.Join("\n", v.Attivita.Select(a =>
                "• " + a.Cosa + (a.Chi.Length > 0 ? " — " + a.Chi : "") + (a.Entro.Length > 0 ? " — entro " + a.Entro : ""))),
            _ => v.TestoCompleto,
        };
        if (string.IsNullOrEmpty(testo))
        {
            Tema.Avvisa(finestra, "Questa scheda è ancora vuota.");
            return;
        }
        try
        {
            Clipboard.SetText(testo);
            App.Current.Notifica("Copiato", "Il testo è negli appunti.");
        }
        catch (Exception e) { Tema.Avvisa(finestra, "Non riesco a copiare: " + e.Message); }
    }

    void Esporta()
    {
        var scelta = FinestraEsporta.Chiedi(finestra, v, stileScelto);
        if (scelta == null) return;
        var d = new SaveFileDialog
        {
            Title = "Esporta la trascrizione",
            FileName = string.Concat(v.Nome.Split(Path.GetInvalidFileNameChars())),
            Filter = Esportatore.Filtro,
            FilterIndex = 1,
            AddExtension = true,
        };
        if (d.ShowDialog(finestra) != true) return;
        try
        {
            Esportatore.Esporta(v, d.FileName, scelta);
            App.Current.Notifica("Esportato", Path.GetFileName(d.FileName));
        }
        catch (Exception e)
        {
            Tema.Avvisa(finestra, "Non riesco a salvare il file:\n" + e.Message);
        }
    }

    void Rinomina()
    {
        var nome = FinestraTesto.Chiedi(finestra, "Rinomina", "Nome della trascrizione:", v.Nome);
        if (string.IsNullOrWhiteSpace(nome)) return;
        v.Nome = nome.Trim();
        titolo.Text = v.Nome;
        Archivio.Salva(v);
    }
}
