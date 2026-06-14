using System;
using System.IO;

namespace Projekat2_MilicaAndrija
{
    class Logger
    {
        private static readonly object fajlLock = new object();
        private static string putanjaLoga = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dnevnik_rada_v2.txt");

        public static void Upisi(string poruka)
        {
            lock (fajlLock)
            {
                try
                {
                    string linija = $"[{DateTime.Now:HH:mm:ss.fff}] {poruka}";

                    Console.WriteLine(linija);

                    File.AppendAllText(putanjaLoga, linija + Environment.NewLine);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Greska pri upisu u log: {ex.Message}");
                }
            }
        }
    }
}