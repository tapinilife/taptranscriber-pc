using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace TapTranscriberPC;

/// <summary>
/// Cloudflare Workers AI: Whisper e modelli aperti. Dichiara di non usare i dati per addestrare.
/// Servono due cose: l'ID dell'account e un token con permesso "Workers AI".
/// Gratis: 10.000 "neuroni" al giorno (circa 3 ore e mezza di audio), si azzerano a mezzanotte UTC.
/// </summary>
sealed class Cloudflare : Servizio
{
    public override string Id => "cloudflare";
    public override string Nome => "Cloudflare";
    public override Privacy Privacy => Privacy.NonAddestra;
    public override bool Trascrive => true;
    public override bool Scrive => true;
    public override int MaxCaratteri => 20_000;
    public override double? SecondiAlGiorno => 3.5 * 3600;
    public override string Descrizione => "Riserva · circa 3 ore e mezza di audio al giorno";
    public override string SitoChiavi => "https://dash.cloudflare.com/profile/api-tokens";
    public override string[] PassiGuida =>
    [
        "Crea un account gratuito su dash.cloudflare.com (basta la mail, niente carta).",
        "Nella home, a destra, copia l'\"Account ID\" (o da Workers AI → \"Use REST API\").",
        "In \"API Tokens\" premi \"Create Token\" → modello \"Workers AI\" → Continue → Create Token, poi copialo.",
        "Torna qui, premi Inserisci e incolla l'Account ID e il token.",
    ];

    public static string Account => Chiavi.Leggi("cloudflare.account");
    static string Token => Chiavi.Leggi("cloudflare.token");
    public override bool Configurato => Account.Length > 0 && Token.Length > 0;

    string Url(string modello) => $"https://api.cloudflare.com/client/v4/accounts/{Uri.EscapeDataString(Account)}/ai/run/{modello}";

    static readonly string[] ModelliTesto = ["@cf/meta/llama-3.3-70b-instruct-fp8-fast", "@cf/mistralai/mistral-small-3.1-24b-instruct"];

    public override async Task<Trascrizione> Trascrivi(byte[] audio, double durata, CancellationToken ct)
    {
        // Il WAV è il formato più sicuro per questo servizio (5 minuti ≈ 10 MB)
        var wav = AudioUtil.OggInWav(audio);
        var corpo = new JsonObject
        {
            ["audio"] = Convert.ToBase64String(wav),
            ["task"] = "transcribe",
        };
        var lingua = Impostazioni.Correnti.Lingua;
        if (lingua.Length > 0) corpo["language"] = lingua;
        if (lingua == "it") corpo["initial_prompt"] = EsempioItaliano;

        using var req = new HttpRequestMessage(HttpMethod.Post, Url("@cf/openai/whisper-large-v3-turbo")) { Content = Json(corpo) };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        var n = JsonNode.Parse(await Invia(req, ct));
        return DaVerbose(n?["result"], durata);
    }

    public override async Task<string> Scrivi(string istruzioni, string testo, CancellationToken ct)
    {
        ErroreServizio? ultimo = null;
        foreach (var modello in ModelliTesto)
        {
            var corpo = new JsonObject
            {
                ["max_tokens"] = 4096,
                ["temperature"] = 0.2,
                ["messages"] = new JsonArray
                {
                    new JsonObject { ["role"] = "system", ["content"] = istruzioni },
                    new JsonObject { ["role"] = "user", ["content"] = Incornicia(testo) },
                },
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, Url(modello)) { Content = Json(corpo) };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
            try
            {
                var r = JsonNode.Parse(await Invia(req, ct))?["result"]?["response"];
                var t = Pulisci(r is JsonValue v && v.TryGetValue<string>(out var s) ? s : r?.ToJsonString() ?? "");
                if (t.Length == 0) throw new ErroreServizio("Cloudflare: risposta vuota");
                return t;
            }
            catch (ErroreServizio e) when (e.Codice is 400 or 404)
            {
                ultimo = e;
            }
        }
        throw ultimo ?? new ErroreServizio("Cloudflare: nessun modello disponibile");
    }

    public override async Task Prova(CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.cloudflare.com/client/v4/accounts/{Uri.EscapeDataString(Account)}/ai/models/search?per_page=1");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        await Invia(req, ct);
    }

    protected override TimeSpan AttesaDa(HttpResponseMessage r, string corpo)
    {
        if (r.Headers.RetryAfter != null) return base.AttesaDa(r, corpo);
        // Quota del giorno finita: riparte a mezzanotte UTC
        if (corpo.Contains("neuron", StringComparison.OrdinalIgnoreCase) || corpo.Contains("daily", StringComparison.OrdinalIgnoreCase)
            || corpo.Contains("allocation", StringComparison.OrdinalIgnoreCase))
            return DateTime.UtcNow.Date.AddDays(1).AddMinutes(1) - DateTime.UtcNow;
        return TimeSpan.FromMinutes(1);
    }
}
