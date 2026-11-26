using System.IO;
using System.Diagnostics;
using TapTranscriberPC;

// Prova: divide un file in pezzi Opus, li rilegge, esporta un docx di esempio.
var file = args[0];
var cartella = Path.Combine(Path.GetTempPath(), "tt-prova-" + Guid.NewGuid().ToString("N")[..6]);
Directory.CreateDirectory(cartella);
var sw = Stopwatch.StartNew();
var pezzi = Preparatore.Prepara(file, cartella, p => { }, CancellationToken.None);
Console.WriteLine($"Preparato in {sw.Elapsed.TotalSeconds:0.0} s: {pezzi.Count} pezzi");
long totale = 0;
foreach (var p in pezzi)
{
    var dati = Cifratura.LeggiFile(Path.Combine(cartella, p.NomeFile))!;
    var pcm = AudioUtil.DecodificaOpus(dati);
    var wav = AudioUtil.OggInWav(dati);
    totale += dati.Length;
    Console.WriteLine($"  pezzo {p.Indice}: inizio {p.Inizio:0.0}s durata {p.Durata:0.0}s silenzioso={p.Silenzioso} opus={dati.Length / 1024} KB decodificati={pcm.Length / 16000.0:0.0}s wav={wav.Length / 1024} KB");
}
var durata = pezzi.Sum(p => p.Durata);
Console.WriteLine($"Durata {durata:0.0}s · opus totale {totale / 1024} KB · {totale / 1024.0 / 1024 / (durata / 3600):0.0} MB/ora");

var v = new Voce { Nome = "Prova riunione", Durata = durata, FileOrigine = file };
v.Parti.Add(new Parte { Inizio = 0, Testo = "Buongiorno a tutti. Partiamo dal primo punto." });
v.Parti.Add(new Parte { Inizio = 300, Testo = "Secondo blocco: \"virgolette\" & <simboli> speciali." });
v.Segmenti.Add(new Segmento(0, 3.5, "Buongiorno a tutti."));
v.Segmenti.Add(new Segmento(3.5, 7, "Partiamo dal primo punto."));
v.Riassunto = "Riunione di prova.\n• Primo punto\n• Secondo punto\nDecisioni: nessuna.";
v.Attivita = [new Attivita { Cosa = "Mandare l'offerta", Chi = "Marco", Entro = "venerdì", Minuto = "12:04" }];
v.Riscritti["Verbale"] = "Verbale di prova.";
foreach (var est in new[] { ".docx", ".txt", ".md", ".srt" })
{
    var f = Path.Combine(cartella, "esporta" + est);
    Esportatore.Esporta(v, f, new SceltaEsportazione { Riscritto = "Verbale" });
    Console.WriteLine($"Esportato {f} ({new FileInfo(f).Length} byte)");
}
Console.WriteLine(Elaboratore.Dividi(string.Join("\n", Enumerable.Repeat("Una frase di prova abbastanza lunga.", 2000)), 14000).Count + " parti di testo");
Console.WriteLine("CARTELLA=" + cartella);
