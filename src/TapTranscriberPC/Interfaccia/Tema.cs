using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace TapTranscriberPC;

/// <summary>Colori (chiaro/scuro come Windows) e mattoncini dell'interfaccia, costruita in codice.</summary>
static class Tema
{
    public static bool Scuro { get; private set; }

    public static SolidColorBrush Viola = null!, Viola2 = null!, ViolaTenue = null!, ViolaTesto = null!,
        Finestra = null!, Pannello = null!, Nav = null!, Testo = null!, Tenue = null!, Bordo = null!,
        Verde = null!, VerdeT = null!, Arancio = null!, ArancioT = null!, Rosso = null!, RossoT = null!, Blu = null!, BluT = null!;

    public static readonly FontFamily Icone = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static readonly FontFamily Carattere = new("Segoe UI Variable Text, Segoe UI");

    public static void Inizializza()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            Scuro = k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { Scuro = false; }

        Viola = B("#5E35B1");
        Viola2 = B("#7E57C2");
        if (!Scuro)
        {
            ViolaTenue = B("#EDE7F6"); ViolaTesto = B("#3C3489"); Finestra = B("#F7F6FA"); Pannello = B("#FFFFFF");
            Nav = B("#F0EEF5"); Testo = B("#1B1B1F"); Tenue = B("#5F5D66"); Bordo = B("#E0DDE7");
            Verde = B("#2E7D32"); VerdeT = B("#E5F3E6"); Arancio = B("#B26A00"); ArancioT = B("#FFF1DB");
            Rosso = B("#C62828"); RossoT = B("#FDE7E7"); Blu = B("#1565C0"); BluT = B("#E3EEFB");
        }
        else
        {
            ViolaTenue = B("#2E2647"); ViolaTesto = B("#D9CCFF"); Finestra = B("#1E1D22"); Pannello = B("#26252B");
            Nav = B("#1A191E"); Testo = B("#EDEBF2"); Tenue = B("#A9A6B2"); Bordo = B("#36343D");
            Verde = B("#7BC67E"); VerdeT = B("#1E3320"); Arancio = B("#F0B54E"); ArancioT = B("#3A2C12");
            Rosso = B("#F28B82"); RossoT = B("#3D1C1C"); Blu = B("#8AB8F2"); BluT = B("#16273D");
        }
    }

    static SolidColorBrush B(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    /// <summary>Impostazioni comuni di ogni finestra: colori, carattere, barra del titolo scura se serve.</summary>
    public static void Prepara(Window w)
    {
        w.Background = Finestra;
        w.Foreground = Testo;
        w.FontFamily = Carattere;
        w.FontSize = 14;
        w.SourceInitialized += (_, _) =>
        {
            if (!Scuro) return;
            var h = new WindowInteropHelper(w).Handle;
            var si = 1;
            DwmSetWindowAttribute(h, 20, ref si, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
        };
        try { w.Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Risorse/app.ico")); }
        catch { /* icona facoltativa */ }
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    // ---------- mattoncini ----------

    public static TextBlock T(string testo, double dimensione = 14, Brush? colore = null, bool grassetto = false, Thickness? margine = null)
    {
        var t = new TextBlock
        {
            Text = testo,
            FontSize = dimensione,
            Foreground = colore ?? Testo,
            TextWrapping = TextWrapping.Wrap,
            Margin = margine ?? new Thickness(0),
        };
        if (grassetto) t.FontWeight = FontWeights.SemiBold;
        return t;
    }

    public static TextBlock Titolo(string testo) => T(testo, 24, grassetto: true, margine: new Thickness(0, 0, 0, 4));
    public static TextBlock Sotto(string testo) => T(testo, 14, Tenue, margine: new Thickness(0, 0, 0, 16));
    public static TextBlock Piccolo(string testo, Brush? colore = null) => T(testo, 12.5, colore ?? Tenue);

    public static TextBlock Icona(string glifo, double dimensione = 16, Brush? colore = null) => new()
    {
        Text = glifo,
        FontFamily = Icone,
        FontSize = dimensione,
        Foreground = colore ?? Testo,
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    public static Border Scheda(UIElement contenuto, Thickness? padding = null, Brush? sfondo = null) => new()
    {
        Child = contenuto,
        Background = sfondo ?? Pannello,
        BorderBrush = sfondo == null ? Bordo : Brushes.Transparent,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = padding ?? new Thickness(16, 14, 16, 14),
        Margin = new Thickness(0, 0, 0, 10),
    };

    public enum TipoTag { Verde, Arancio, Rosso, Blu, Viola, Neutro }

    public static Border Tag(string testo, TipoTag tipo)
    {
        var (sfondo, colore) = tipo switch
        {
            TipoTag.Verde => (VerdeT, Verde),
            TipoTag.Arancio => (ArancioT, Arancio),
            TipoTag.Rosso => (RossoT, Rosso),
            TipoTag.Blu => (BluT, Blu),
            TipoTag.Viola => (ViolaTenue, ViolaTesto),
            _ => (Nav, Tenue),
        };
        return new Border
        {
            Background = sfondo,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 1, 8, 2),
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = testo, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = colore },
        };
    }

    public static Border TagPrivacy(Privacy p) => p switch
    {
        Privacy.NonAddestra => Tag("Non addestra", TipoTag.Verde),
        Privacy.AddestramentoSpento => Tag("Addestramento spento", TipoTag.Arancio),
        _ => Tag("Addestra", TipoTag.Rosso),
    };

    public static Button Bottone(string testo, Action? click = null, bool primario = false, bool rosso = false, bool piccolo = false)
    {
        var b = new Button
        {
            Content = testo,
            Padding = piccolo ? new Thickness(10, 3, 10, 4) : new Thickness(14, 6, 14, 7),
            Margin = new Thickness(6, 0, 0, 0),
            FontSize = piccolo ? 12.5 : 14,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            MinWidth = piccolo ? 0 : 80,
        };
        if (primario)
        {
            b.Background = Viola;
            b.Foreground = Brushes.White;
            b.BorderBrush = Viola;
        }
        else
        {
            b.Background = Pannello;
            b.Foreground = rosso ? Rosso : Testo;
            b.BorderBrush = Bordo;
        }
        if (click != null) b.Click += (_, _) => click();
        return b;
    }

    public static TextBlock Collegamento(string testo, Action click, double dimensione = 14)
    {
        var h = new Hyperlink(new Run(testo)) { Foreground = Viola2, TextDecorations = null, Cursor = Cursors.Hand };
        h.Click += (_, _) => click();
        h.MouseEnter += (_, _) => h.TextDecorations = TextDecorations.Underline;
        h.MouseLeave += (_, _) => h.TextDecorations = null;
        return new TextBlock(h) { FontSize = dimensione, TextWrapping = TextWrapping.Wrap };
    }

    public static void ApriSito(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception e) { Registro.Errore("Apertura sito", e); }
    }

    public static StackPanel Riga(params UIElement[] elementi)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var e in elementi) p.Children.Add(e);
        return p;
    }

    /// <summary>Riga con un elemento che si allarga a sinistra e gli altri a destra.</summary>
    public static Grid RigaLarga(UIElement sinistra, params UIElement[] destra)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(sinistra);
        for (var i = 0; i < destra.Length; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(destra[i], i + 1);
            g.Children.Add(destra[i]);
        }
        return g;
    }

    public static StackPanel Colonna(params UIElement[] elementi)
    {
        var p = new StackPanel();
        foreach (var e in elementi) p.Children.Add(e);
        return p;
    }

    public static Border Separatore() => new() { Height = 1, Background = Bordo, Margin = new Thickness(0, 10, 0, 10) };

    /// <summary>Quadratino con icona (come nelle schede delle anteprime).</summary>
    public static Border Quadrato(string glifo, Brush? sfondo = null, Brush? colore = null) => new()
    {
        Width = 36,
        Height = 36,
        CornerRadius = new CornerRadius(8),
        Background = sfondo ?? ViolaTenue,
        Margin = new Thickness(0, 0, 12, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Child = Icona(glifo, 16, colore ?? ViolaTesto),
    };

    public static CheckBox Spunta(string testo, bool valore, Action<bool> cambia, string? spiegazione = null)
    {
        var c = new CheckBox
        {
            IsChecked = valore,
            Margin = new Thickness(0, 6, 0, 6),
            VerticalContentAlignment = VerticalAlignment.Top,
            Content = spiegazione == null
                ? T(testo)
                : Colonna(T(testo, grassetto: true), Piccolo(spiegazione)),
        };
        c.Checked += (_, _) => cambia(true);
        c.Unchecked += (_, _) => cambia(false);
        return c;
    }

    /// <summary>Riquadro tratteggiato per trascinare i file.</summary>
    public static Grid Tratteggio(UIElement contenuto)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        g.Children.Add(new Rectangle
        {
            RadiusX = 12,
            RadiusY = 12,
            Stroke = Viola2,
            StrokeThickness = 2,
            StrokeDashArray = [4, 3],
            Fill = ViolaTenue,
        });
        g.Children.Add(new Border { Padding = new Thickness(24, 26, 24, 26), Child = contenuto });
        return g;
    }

    public static MessageBoxResult Chiedi(Window? padre, string domanda, string titolo = "TapTranscriber PC") =>
        padre != null
            ? MessageBox.Show(padre, domanda, titolo, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            : MessageBox.Show(domanda, titolo, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);

    public static void Avvisa(Window? padre, string testo, string titolo = "TapTranscriber PC")
    {
        if (padre != null) MessageBox.Show(padre, testo, titolo, MessageBoxButton.OK, MessageBoxImage.Information);
        else MessageBox.Show(testo, titolo, MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
