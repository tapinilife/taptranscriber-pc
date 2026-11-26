using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace TapTranscriberPC;

enum Sezione { Trascrivi, Archivio, Guida, Impostazioni }

/// <summary>Finestra principale: menu a sinistra (Trascrivi, Archivio, Guida, Impostazioni) e pagina a destra.</summary>
sealed class FinestraPrincipale : Window
{
    readonly ContentControl contenuto = new();
    readonly Dictionary<Sezione, Border> voci = new();
    readonly TextBlock contatore = new() { FontSize = 11, Foreground = Brushes.White, Margin = new Thickness(7, 0, 7, 1) };
    readonly Border pallino;

    public FinestraPrincipale()
    {
        Title = "TapTranscriber PC";
        Width = 1040;
        Height = 720;
        MinWidth = 720;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Tema.Prepara(this);

        pallino = new Border
        {
            Background = Tema.Viola,
            CornerRadius = new CornerRadius(10),
            Child = contatore,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };

        var menu = new DockPanel { Background = Tema.Nav, Width = 210, LastChildFill = false };
        var sopra = new StackPanel { Margin = new Thickness(8, 12, 8, 8) };
        sopra.Children.Add(VoceMenu(Sezione.Trascrivi, "", "Trascrivi", pallino));
        sopra.Children.Add(VoceMenu(Sezione.Archivio, "", "Archivio"));
        sopra.Children.Add(VoceMenu(Sezione.Guida, "", "Guida"));
        DockPanel.SetDock(sopra, Dock.Top);
        menu.Children.Add(sopra);
        var sotto = new StackPanel { Margin = new Thickness(8) };
        sotto.Children.Add(VoceMenu(Sezione.Impostazioni, "", "Impostazioni"));
        DockPanel.SetDock(sotto, Dock.Bottom);
        menu.Children.Add(sotto);

        var griglia = new Grid();
        griglia.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        griglia.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        griglia.Children.Add(new Border { Child = menu, BorderBrush = Tema.Bordo, BorderThickness = new Thickness(0, 0, 1, 0) });
        Grid.SetColumn(contenuto, 1);
        griglia.Children.Add(contenuto);
        Content = griglia;

        // Trascina i file ovunque sulla finestra
        AllowDrop = true;
        DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
            var n = Coda.Aggiungi(EspandiCartelle(files));
            if (n == 0) Tema.Avvisa(this, "Nessun file audio o video da aggiungere (o sono già in coda).");
            Vai(Sezione.Trascrivi);
        };

        Coda.Cambiato += AggiornaContatore;
        Closed += (_, _) => Coda.Cambiato -= AggiornaContatore;
        AggiornaContatore();
        Vai(Sezione.Trascrivi);
    }

    static IEnumerable<string> EspandiCartelle(IEnumerable<string> elementi)
    {
        foreach (var e in elementi)
        {
            if (Directory.Exists(e))
            {
                foreach (var f in Directory.EnumerateFiles(e).Where(Sorgente.Supportato).OrderBy(f => f)) yield return f;
            }
            else yield return e;
        }
    }

    Border VoceMenu(Sezione s, string glifo, string testo, UIElement? extra = null)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(Tema.Icona(glifo, 16));
        var t = Tema.T(testo);
        t.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(t, 1);
        g.Children.Add(t);
        if (extra != null)
        {
            Grid.SetColumn(extra, 2);
            g.Children.Add(extra);
        }
        var indicatore = new Border
        {
            Width = 3,
            Margin = new Thickness(-10, 9, 0, 9),
            CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent,
        };
        var interno = new Grid();
        interno.Children.Add(g);
        interno.Children.Add(indicatore);
        var b = new Border
        {
            Child = interno,
            Padding = new Thickness(10, 9, 10, 9),
            Margin = new Thickness(0, 1, 0, 1),
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Tag = indicatore,
        };
        b.MouseLeftButtonUp += (_, _) => Vai(s);
        b.MouseEnter += (_, _) => { if (b.Background != Tema.Pannello) b.Background = Tema.ViolaTenue; };
        b.MouseLeave += (_, _) => { if (b.Background != Tema.Pannello) b.Background = Brushes.Transparent; };
        voci[s] = b;
        return b;
    }

    void Evidenzia(Sezione s)
    {
        foreach (var (k, b) in voci)
        {
            var attiva = k == s;
            b.Background = attiva ? Tema.Pannello : Brushes.Transparent;
            ((Border)b.Tag).Background = attiva ? Tema.Viola : Brushes.Transparent;
        }
    }

    void AggiornaContatore() => Dispatcher.BeginInvoke(() =>
    {
        var n = Coda.DaFare;
        contatore.Text = n.ToString();
        pallino.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
    });

    public void Vai(Sezione s)
    {
        contenuto.Content = s switch
        {
            Sezione.Trascrivi => new PaginaTrascrivi(this),
            Sezione.Archivio => new PaginaArchivio(this),
            Sezione.Guida => new PaginaGuida(this),
            _ => new PaginaImpostazioni(this),
        };
        Evidenzia(s);
    }

    public void ApriVoce(Voce v)
    {
        contenuto.Content = new PaginaVoce(v, this);
        Evidenzia(Sezione.Archivio);
    }
}

/// <summary>Base delle pagine: margini e scorrimento.</summary>
abstract class Pagina : UserControl
{
    protected readonly StackPanel Corpo = new() { Margin = new Thickness(28, 22, 28, 28), MaxWidth = 980 };

    protected Pagina(bool scorre = true)
    {
        if (scorre)
            Content = new ScrollViewer { Content = Corpo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }
}
