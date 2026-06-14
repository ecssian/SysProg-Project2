using System;
using System.Threading;

namespace Projekat2_MilicaAndrija
{
    class StavkaKesa
    {
        public int BrojReci { get; set; }
        public DateTime VremeIsticanja { get; set; }
        public bool ImaRezultat { get; set; }

        public SemaphoreSlim KatanacZaObradu { get; } = new SemaphoreSlim(1, 1);
    }
}