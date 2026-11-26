using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TapTranscriberPC;

/// <summary>
/// Solo per lo sviluppo: con la variabile d'ambiente TTPC_FOTO=&lt;cartella&gt; l'app usa dati di prova,
/// non tocca Windows (niente Invia a, menu, avvio) e salva le foto di tutte le schermate, poi si chiude.
/// </summary>
static class Fotografie
{
    public static string? Cartella { get; } = Environment.GetEnvironmentVariable("TTPC_FOTO");
    public static bool Attive => !string.IsNullOrEmpty(Cartella);

    public static async Task Scatta(App app)
    {
        Directory.CreateDirectory(Cartella!);
        var voce = VoceDiProva();
        Archivio.Salva(voce);

        var guida = new GuidaIniziale { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, ShowActivated = false };
        guida.Show();
        for (var i = 0; i < 4; i++)
        {
            await Foto(guida, $"01-guida-{i + 1}");
            guida.GetType().GetField("passo", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(guida, i + 1);
            guida.GetType().GetMethod("Mostra", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(guida, null);
        }
        guida.Close();

        var f = new FinestraPrincipale { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0, ShowActivated = false };
        f.Show();
        await Foto(f, "02-trascrivi");
        f.Vai(Sezione.Archivio);
        await Foto(f, "03-archivio");
        f.ApriVoce(voce);
        await Foto(f, "04-voce-trascrizione");
        foreach (var (indice, nome) in new[] { (1, "riassunto"), (2, "riscritto"), (3, "attivita") })
        {
            var schede = Trova<System.Windows.Controls.TabControl>(f);
            if (schede != null) schede.SelectedIndex = indice;
            await Foto(f, "05-voce-" + nome);
        }
        f.Vai(Sezione.Guida);
        await Foto(f, "06-guida");
        f.Vai(Sezione.Impostazioni);
        await Foto(f, "07-impostazioni");

        var chiave = (Window)Activator.CreateInstance(typeof(FinestraChiave), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance,
            null, [null, Servizi.Trova("mistral")!], null)!;
        chiave.WindowStartupLocation = WindowStartupLocation.Manual;
        chiave.Left = -20000;
        chiave.ShowActivated = false;
        chiave.Show();
        await Foto(chiave, "08-chiave-mistral");
        chiave.Close();

        var rilasci = new List<Rilascio>
        {
            new(new Version(1, 2, 0), "- Esporta anche in PDF.\n- Ricerca più veloce nell'archivio.", DateTime.Now, "x", 8_800_000, "y"),
            new(new Version(1, 1, 0), "- Aggiunto Cloudflare come riserva.", DateTime.Now.AddDays(-8), "x", 8_700_000, "y"),
        };
        var agg = (Window)Activator.CreateInstance(typeof(FinestraAggiornamento), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance,
            null, [null, rilasci], null)!;
        agg.WindowStartupLocation = WindowStartupLocation.Manual;
        agg.Left = -20000;
        agg.ShowActivated = false;
        agg.Show();
        await Foto(agg, "09-aggiornamento");
        agg.Close();

        f.Close();
        app.Esci();
    }

    static T? Trova<T>(DependencyObject o) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
        {
            var c = VisualTreeHelper.GetChild(o, i);
            if (c is T t) return t;
            if (Trova<T>(c) is { } r) return r;
        }
        return null;
    }

    static async Task Foto(Window w, string nome)
    {
        await w.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await Task.Delay(400);
        w.UpdateLayout();
        var el = (FrameworkElement)w.Content;
        var rtb = new RenderTargetBitmap((int)el.ActualWidth, (int)el.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        var sfondo = new DrawingVisual();
        using (var dc = sfondo.RenderOpen())
        {
            dc.DrawRectangle(w.Background, null, new Rect(0, 0, el.ActualWidth, el.ActualHeight));
            dc.DrawRectangle(new VisualBrush(el) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, el.ActualWidth, el.ActualHeight), Stretch = Stretch.None }, null, new Rect(0, 0, el.ActualWidth, el.ActualHeight));
        }
        rtb.Render(sfondo);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        await using var fs = File.Create(Path.Combine(Cartella!, nome + ".png"));
        enc.Save(fs);
    }

    static Voce VoceDiProva()
    {
        var v = new Voce
        {
            Nome = "Riunione settimanale",
            FileOrigine = @"C:\Riunioni\Riunione settimanale.mp3",
            Durata = 58 * 60 + 11,
            Data = DateTime.Now.AddHours(-2),
            Servizi = ["groq"],
            Riassunto = "Riunione settimanale del gruppo tecnico su offerta al cliente, lotto 3 e fornitori.\n" +
                        "• L'offerta va aggiornata con i nuovi costi del materiale.\n• Sul lotto 3 sono emerse differenze nelle misure.\n" +
                        "• Serve un incontro con il fornitore per i tempi di consegna.\nDecisioni: si manda l'offerta entro venerdì.",
            ServizioRiassunto = "Mistral",
            Attivita =
            [
                new Attivita { Cosa = "Mandare l'offerta aggiornata al cliente", Chi = "Marco", Entro = "venerdì 28/11", Minuto = "12:04" },
                new Attivita { Cosa = "Verificare le misure del lotto 3", Chi = "Giulia", Entro = "lunedì 1/12", Minuto = "24:37" },
                new Attivita { Cosa = "Fissare la riunione con il fornitore", Chi = "Nico", Minuto = "41:15" },
            ],
            ServizioAttivita = "Mistral",
        };
        v.Parti.Add(new Parte { Inizio = 0, Testo = "Buongiorno a tutti. Allora, partiamo dal primo punto: l'offerta per il cliente.\nMarco, ci aggiorni tu?" });
        v.Parti.Add(new Parte { Inizio = 301, Testo = "Sì. I prezzi del materiale sono saliti, quindi l'offerta va rifatta. Entro venerdì la mando." });
        v.Parti.Add(new Parte { Inizio = 598, Testo = "Passiamo al lotto 3: Giulia, cosa è emerso dalle misure?" });
        return v;
    }
}
