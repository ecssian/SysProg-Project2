using System;
using System.Net;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using System.Text.RegularExpressions;
using System.Text.Json;
using DotNetEnv;

namespace Projekat2_MilicaAndrija
{
    class Program
    {
        static ConcurrentQueue<HttpListenerContext> redZahteva = new ConcurrentQueue<HttpListenerContext>();

        static SemaphoreSlim signalZahteva = new SemaphoreSlim(0);

        static ConcurrentDictionary<string, StavkaKesa> kesMemorija = new ConcurrentDictionary<string, StavkaKesa>();

        static string rootFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "RootFolder");

        static async Task Main(string[] args)
        {
            Env.Load();
            string portIzEnva = Environment.GetEnvironmentVariable("SERVER_PORT") ?? "5050";
            int brojRadnika = int.Parse(Environment.GetEnvironmentVariable("BROJ_RADNIKA") ?? "5");

            if (!Directory.Exists(rootFolder)) Directory.CreateDirectory(rootFolder);

            HttpListener listener = new HttpListener();
            listener.Prefixes.Add($"http://localhost:{portIzEnva}/");
            listener.Start();
            Console.WriteLine($"[Asinhroni Server] Slusa na portu {portIzEnva}...");
            Logger.Upisi("Server je uspesno pokrenut.");

            Thread producerNit = new Thread(() => PrijemZahteva(listener));
            producerNit.Start();

            Task[] radnici = new Task[brojRadnika];
            for (int i = 0; i < brojRadnika; i++)
            {
                radnici[i] = ObradaRadnikAsync(i);
            }

            await Task.WhenAll(radnici);
        }

        static void PrijemZahteva(HttpListener listener)
        {
            while (true)
            {
                try
                {
                    var context = listener.GetContext();
                    redZahteva.Enqueue(context);

                    signalZahteva.Release();
                }
                catch (Exception ex)
                {
                    Logger.Upisi($"[Producer Greska] {ex.Message}");
                }
            }
        }

        static async Task ObradaRadnikAsync(int idRadnika)
        {
            while (true)
            {
                await signalZahteva.WaitAsync();

                if (redZahteva.TryDequeue(out var context))
                {

                    await ObradiPojedinacniZahtevAsync(context, idRadnika).ContinueWith(prethodniTask =>
                    {
                        if (prethodniTask.IsFaulted)
                        {
                            Logger.Upisi($"[Radnik {idRadnika}] Greska: {prethodniTask.Exception.InnerException?.Message}");
                        }
                        else
                        {
                            Logger.Upisi($"[Radnik {idRadnika}] Uspesno obradio zahtev.");
                        }
                    });
                }
            }
        }

        static async Task ObradiPojedinacniZahtevAsync(HttpListenerContext context, int idRadnika)
        {
            string nazivFajla = context.Request.Url.AbsolutePath.TrimStart('/');

            if (string.IsNullOrWhiteSpace(nazivFajla) || nazivFajla.Contains("..") || nazivFajla.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                await PosaljiOdgovorAsync(context, new { greska = "Nevalidan ili opasan naziv fajla." }, 400);
                return; 
            }

            await Task.Delay(Random.Shared.Next(100, 400));

            StavkaKesa stavka = kesMemorija.GetOrAdd(nazivFajla, _ => new StavkaKesa());

            int finalniBrojReci = 0;
            bool izKesa = false;

            await stavka.KatanacZaObradu.WaitAsync();
            try
            {
                if (stavka.ImaRezultat && DateTime.Now <= stavka.VremeIsticanja)
                {
                    finalniBrojReci = stavka.BrojReci;
                    izKesa = true;
                }
                else
                {
                    string[] pronadjeniFajlovi = Directory.GetFiles(rootFolder, nazivFajla, SearchOption.AllDirectories);
                    if (pronadjeniFajlovi.Length == 0)
                    {
                        await PosaljiOdgovorAsync(context, new { greska = "Trazeni fajl ne postoji." }, 404);
                        return;
                    }

                    string tekst = await File.ReadAllTextAsync(pronadjeniFajlovi[0]);

                    Regex regex = new Regex(@"\b\p{Lu}\p{L}{5,}\b");
                    finalniBrojReci = regex.Matches(tekst).Count;

                    stavka.BrojReci = finalniBrojReci;
                    stavka.VremeIsticanja = DateTime.Now.AddSeconds(15);
                    stavka.ImaRezultat = true;
                }
            }
            finally
            {
                stavka.KatanacZaObradu.Release(); 
            }

            var rezultat = new
            {
                fajl = nazivFajla,
                pronadjene_reci = finalniBrojReci,
                ucitano_iz_kesa = izKesa
            };

            await PosaljiOdgovorAsync(context, rezultat, 200);
        }

        static async Task PosaljiOdgovorAsync(HttpListenerContext context, object podaci, int statusCode)
        {
            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/json";

            var opcije = new JsonSerializerOptions { WriteIndented = true };
            string jsonOdgovor = JsonSerializer.Serialize(podaci, opcije);

            byte[] buffer = System.Text.Encoding.UTF8.GetBytes(jsonOdgovor);
            context.Response.ContentLength64 = buffer.Length;

            await context.Response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
            context.Response.OutputStream.Close();
        }
    }
}