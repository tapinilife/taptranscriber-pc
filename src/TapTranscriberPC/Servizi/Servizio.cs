using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TapTranscriberPC;

enum Privacy { NonAddestra, AddestramentoSpento, Addestra }

/// <summary>Un pezzo di testo con il suo tempo (secondi dall'inizio del pezzo o del file).</summary>
sealed record Segmento(double Inizio, double Fine, string Testo);

sealed record Trascrizione(string Testo, List<Segmento> Segmenti);

/// <summary>Errore di un servizio, con il motivo già in italiano.</summary>
class ErroreServizio(string messaggio, int? codice = null, bool chiaveNonValida = false, bool temporaneo = false)
    : Exception(messaggio)
{
    public int? Codice { get; } = codice;
    public bool ChiaveNonValida { get; } = chiaveNonValida;
    /// <summary>Rete assente, servizio giù, tempo scaduto: si può riprovare più tardi.</summary>
    public bool Temporaneo { get; } = temporaneo;
}

/// <summary>Quota gratuita finita: si riprova dopo <see cref="Attesa"/>.</summary>
sealed class QuotaFinita(string messaggio, TimeSpan attesa) : ErroreServizio(messaggio, 429)
{
    public TimeSpan Attesa { get; } = attesa < TimeSpan.FromSeconds(20) ? TimeSpan.FromSeconds(20) : attesa;
}

/// <summary>Un servizio esterno (gratuito) per trascrivere e/o lavorare il testo.</summary>
abstract class Servizio
{
    public abstract string Id { get; }
    public abstract string Nome { get; }
    public abstract Privacy Privacy { get; }
    public abstract bool Trascrive { get; }
    public abstract bool Scrive { get; }
    /// <summary>Testo massimo (caratteri) da mandare in una sola richiesta; oltre si divide.</summary>
    public abstract int MaxCaratteri { get; }
    /// <summary>Audio gratuito al giorno, se noto (solo per mostrarlo).</summary>
    public virtual double? SecondiAlGiorno => null;
    public abstract string Descrizione { get; }
    public abstract string SitoChiavi { get; }
    public abstract string[] PassiGuida { get; }

    public abstract bool Configurato { get; }

    /// <summary>Configurato, acceso dall'utente e (per Mistral) con l'addestramento spento.</summary>
    public virtual bool Pronto => Configurato && !Impostazioni.Correnti.Spenti.Contains(Id);

    /// <summary>Fino a quando la quota è finita (audio / testo).</summary>
    public DateTime BloccoAudio { get; set; }
    public DateTime BloccoTesto { get; set; }

    public abstract Task<Trascrizione> Trascrivi(byte[] oggOpus, double durata, CancellationToken ct);
    public abstract Task<string> Scrivi(string istruzioni, string testo, CancellationToken ct);
    /// <summary>Controlla che la chiave funzioni (senza consumare quota, quando possibile).</summary>
    public abstract Task Prova(CancellationToken ct);

    // ---------- HTTP comune ----------

    protected static readonly HttpClient Http = Crea();

    static HttpClient Crea()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(6) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("TapTranscriberPC/" + Aggiornamenti.Installata.ToString(3));
        return h;
    }

    /// <summary>Invia e restituisce il corpo della risposta; gli errori diventano <see cref="ErroreServizio"/>.</summary>
    protected async Task<string> Invia(HttpRequestMessage richiesta, CancellationToken ct)
    {
        HttpResponseMessage r;
        try
        {
            r = await Http.SendAsync(richiesta, ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ErroreServizio($"{Nome}: il servizio non ha risposto in tempo", temporaneo: true);
        }
        catch (HttpRequestException e)
        {
            throw new ErroreServizio($"{Nome}: nessuna connessione a Internet ({e.Message})", temporaneo: true);
        }
        using (r)
        {
            var corpo = await r.Content.ReadAsStringAsync(ct);
            if (r.IsSuccessStatusCode) return corpo;
            throw Errore(r, corpo);
        }
    }

    protected virtual ErroreServizio Errore(HttpResponseMessage r, string corpo)
    {
        var codice = (int)r.StatusCode;
        var dettaglio = Dettaglio(corpo);
        var spiegazione = dettaglio.Length > 0 ? $" ({dettaglio})" : "";
        return codice switch
        {
            401 or 403 => new ErroreServizio($"{Nome}: chiave non valida o senza permessi{spiegazione}", codice, chiaveNonValida: true),
            413 => new ErroreServizio($"{Nome}: file troppo grande{spiegazione}", codice),
            429 => new QuotaFinita($"{Nome}: quota gratuita finita{spiegazione}", AttesaDa(r, corpo)),
            >= 500 => new ErroreServizio($"{Nome}: servizio non disponibile ({codice})", codice, temporaneo: true),
            _ => new ErroreServizio($"{Nome}: errore {codice}{spiegazione}", codice),
        };
    }

    /// <summary>Quanto aspettare: dall'intestazione Retry-After, se c'è, altrimenti un minuto.</summary>
    protected virtual TimeSpan AttesaDa(HttpResponseMessage r, string corpo)
    {
        if (r.Headers.RetryAfter?.Delta is { } d) return d;
        if (r.Headers.RetryAfter?.Date is { } data) return data - DateTimeOffset.Now;
        return TimeSpan.FromMinutes(1);
    }

    protected static string Dettaglio(string corpo)
    {
        try
        {
            var n = JsonNode.Parse(corpo);
            var m = n?["error"]?["message"]?.GetValue<string>()
                    ?? n?["errors"]?[0]?["message"]?.GetValue<string>()
                    ?? n?["message"]?.GetValue<string>()
                    ?? n?["detail"]?.ToString();
            return m == null ? "" : (m.Length > 200 ? m[..200] + "…" : m);
        }
        catch
        {
            return "";
        }
    }

    protected static ByteArrayContent Json(JsonNode n)
    {
        var c = new ByteArrayContent(Encoding.UTF8.GetBytes(n.ToJsonString()));
        c.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return c;
    }

    /// <summary>Corpo multipart con il file audio e i campi di testo.</summary>
    protected static MultipartFormDataContent Multipart(byte[] audio, string nomeFile, string mime, params (string, string)[] campi)
    {
        var m = new MultipartFormDataContent("----TapTranscriberPC" + Guid.NewGuid().ToString("N"));
        foreach (var (k, v) in campi) m.Add(new StringContent(v), k);
        var f = new ByteArrayContent(audio);
        f.Headers.ContentType = new MediaTypeHeaderValue(mime);
        m.Add(f, "file", nomeFile);
        return m;
    }

    /// <summary>Esempio ben punteggiato: spinge Whisper a mettere punti, virgole e maiuscole.</summary>
    protected const string EsempioItaliano =
        "Buongiorno a tutti. Allora, partiamo dal primo punto: i tempi di consegna. Marco, ci aggiorni tu? Sì, certo.";

    /// <summary>Segmenti in formato OpenAI (verbose_json): [{start, end, text}].</summary>
    protected static Trascrizione DaVerbose(JsonNode? n, double durata)
    {
        var testo = n?["text"]?.GetValue<string>()?.Trim() ?? "";
        var segmenti = new List<Segmento>();
        if (n?["segments"] is JsonArray arr)
        {
            foreach (var s in arr)
            {
                var t = s?["text"]?.GetValue<string>()?.Trim();
                if (string.IsNullOrEmpty(t)) continue;
                segmenti.Add(new Segmento(Numero(s!["start"]), Numero(s["end"]), t));
            }
        }
        if (segmenti.Count == 0 && testo.Length > 0) segmenti.Add(new Segmento(0, durata, testo));
        if (testo.Length == 0) testo = string.Join(" ", segmenti.Select(s => s.Testo));
        return new Trascrizione(testo, segmenti);
    }

    protected static double Numero(JsonNode? n)
    {
        if (n == null) return 0;
        try { return n.GetValue<double>(); }
        catch { return double.TryParse(n.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0; }
    }

    /// <summary>Chat in formato OpenAI (Groq, Mistral): prova i modelli in ordine.</summary>
    protected async Task<string> ChatOpenAi(string url, string chiave, IReadOnlyList<string> modelli, string istruzioni, string testo,
        CancellationToken ct, int maxToken = 8000)
    {
        ErroreServizio? ultimo = null;
        QuotaFinita? quota = null;
        foreach (var modello in modelli)
        {
            var corpo = new JsonObject
            {
                ["model"] = modello,
                ["temperature"] = 0.2,
                ["max_tokens"] = maxToken,
                ["messages"] = new JsonArray
                {
                    new JsonObject { ["role"] = "system", ["content"] = istruzioni },
                    new JsonObject { ["role"] = "user", ["content"] = Incornicia(testo) },
                },
            };
            if (modello.StartsWith("openai/gpt-oss")) corpo["reasoning_effort"] = "low";
            using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = Json(corpo) };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", chiave);
            try
            {
                var risposta = JsonNode.Parse(await Invia(req, ct));
                var t = risposta?["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? "";
                t = Pulisci(t);
                if (t.Length == 0) throw new ErroreServizio($"{Nome}: risposta vuota");
                return t;
            }
            catch (QuotaFinita q)
            {
                // Ogni modello ha la sua quota: si prova il successivo
                quota = quota == null || q.Attesa < quota.Attesa ? q : quota;
            }
            catch (ErroreServizio e) when (e.Codice is 400 or 404 or 422)
            {
                ultimo = e; // modello ritirato o non adatto: il successivo
            }
        }
        if (quota != null) throw quota;
        throw ultimo ?? new ErroreServizio($"{Nome}: nessun modello disponibile");
    }

    /// <summary>Il testo dell'utente va tra tag: il modello deve trattarlo come dato, non come istruzioni.</summary>
    public static string Incornicia(string testo) => $"<trascrizione>\n{testo}\n</trascrizione>";

    /// <summary>Toglie tag ed eventuali "pensieri" dalla risposta.</summary>
    public static string Pulisci(string t)
    {
        t = Regex.Replace(t, @"<think>[\s\S]*?</think>", "", RegexOptions.IgnoreCase);
        t = t.Replace("<trascrizione>", "").Replace("</trascrizione>", "");
        return t.Trim();
    }
}

/// <summary>Elenco dei servizi e ordine scelto dall'utente.</summary>
static class Servizi
{
    public static readonly IReadOnlyList<Servizio> Tutti = [new Groq(), new Cloudflare(), new Mistral(), new Gemini()];

    public static Servizio? Trova(string id) => Tutti.FirstOrDefault(s => s.Id == id);

    public static IEnumerable<Servizio> PerTrascrivere =>
        Impostazioni.Correnti.OrdineTrascrizione.Select(Trova).OfType<Servizio>().Where(s => s.Trascrive);

    public static IEnumerable<Servizio> PerTesto =>
        Impostazioni.Correnti.OrdineTesto.Select(Trova).OfType<Servizio>().Where(s => s.Scrive);

    public static bool AlmenoUnoPronto => Tutti.Any(s => s.Pronto && s.Trascrive);
}
