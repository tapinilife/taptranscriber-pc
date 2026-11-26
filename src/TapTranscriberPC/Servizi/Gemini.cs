using System.Net.Http;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TapTranscriberPC;

/// <summary>
/// Gemini di Google: ultima riserva. Nel piano gratuito Google può usare i dati per migliorare i servizi,
/// quindi parte spento e lo accende solo l'utente. L'audio va "in linea" nella richiesta (mai caricato come file).
/// </summary>
sealed class Gemini : Servizio
{
    public override string Id => "gemini";
    public override string Nome => "Gemini";
    public override Privacy Privacy => Privacy.Addestra;
    public override bool Trascrive => true;
    public override bool Scrive => true;
    public override int MaxCaratteri => 400_000;
    public override string Descrizione => "Ultima riserva, spenta finché non la accendi";
    public override string SitoChiavi => "https://aistudio.google.com/apikey";
    public override string[] PassiGuida =>
    [
        "Accedi con il tuo account Google e, se lo chiede, accetta le condizioni di Google AI Studio.",
        "Premi \"Create API key\" (se chiede un progetto va bene quello proposto) e copia la chiave (inizia con AIza).",
        "Torna qui, premi Inserisci, Incolla e Salva. Poi accendila nelle Impostazioni, se vuoi usarla.",
    ];

    static string Chiave => Chiavi.Leggi("gemini");
    public override bool Configurato => Chiave.Length > 0;

    const string Modello = "gemini-flash-latest";

    public override async Task<Trascrizione> Trascrivi(byte[] audio, double durata, CancellationToken ct)
    {
        var lingua = Impostazioni.Correnti.Lingua == "it" ? " L'audio è in italiano." : "";
        var parti = new JsonArray
        {
            new JsonObject
            {
                ["text"] = "Trascrivi fedelmente e per intero il parlato di questo audio." + lingua +
                           " Usa la punteggiatura corretta e vai a capo quando cambia chi parla. " +
                           "Rispondi SOLO con il testo trascritto, senza commenti né intestazioni.",
            },
            new JsonObject
            {
                ["inline_data"] = new JsonObject { ["mime_type"] = "audio/ogg", ["data"] = Convert.ToBase64String(audio) },
            },
        };
        var testo = await Genera(null, parti, ct);
        return new Trascrizione(testo, [new Segmento(0, durata, testo)]);
    }

    public override Task<string> Scrivi(string istruzioni, string testo, CancellationToken ct) =>
        Genera(istruzioni, new JsonArray { new JsonObject { ["text"] = Incornicia(testo) } }, ct);

    async Task<string> Genera(string? istruzioni, JsonArray parti, CancellationToken ct)
    {
        var corpo = new JsonObject
        {
            ["contents"] = new JsonArray { new JsonObject { ["role"] = "user", ["parts"] = parti } },
            ["generationConfig"] = new JsonObject { ["temperature"] = 0.2 },
        };
        if (istruzioni != null)
            corpo["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray { new JsonObject { ["text"] = istruzioni } } };

        using var req = new HttpRequestMessage(HttpMethod.Post,
            $"https://generativelanguage.googleapis.com/v1beta/models/{Modello}:generateContent") { Content = Json(corpo) };
        req.Headers.Add("x-goog-api-key", Chiave);
        var n = JsonNode.Parse(await Invia(req, ct));
        var sb = new StringBuilder();
        if (n?["candidates"]?[0]?["content"]?["parts"] is JsonArray risposta)
        {
            foreach (var p in risposta)
            {
                if (p?["thought"]?.GetValue<bool>() == true) continue;
                sb.Append(p?["text"]?.GetValue<string>());
            }
        }
        var t = Pulisci(sb.ToString());
        if (t.Length == 0) throw new ErroreServizio("Gemini: risposta vuota");
        return t;
    }

    public override async Task Prova(CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://generativelanguage.googleapis.com/v1beta/models?pageSize=1");
        req.Headers.Add("x-goog-api-key", Chiave);
        await Invia(req, ct);
    }

    protected override TimeSpan AttesaDa(HttpResponseMessage r, string corpo)
    {
        // Google mette l'attesa nel corpo: "retryDelay": "37s"
        var m = Regex.Match(corpo, "\"retryDelay\"\\s*:\\s*\"(\\d+)(?:\\.\\d+)?s\"");
        if (m.Success) return TimeSpan.FromSeconds(int.Parse(m.Groups[1].Value) + 2);
        if (corpo.Contains("PerDay", StringComparison.OrdinalIgnoreCase)) return TimeSpan.FromHours(1);
        return base.AttesaDa(r, corpo);
    }
}
