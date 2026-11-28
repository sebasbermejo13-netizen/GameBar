// Tiempo preciso y fotogramas al ritmo del monitor (60, 120, 144, 165 Hz...).
// - Clock: el reloj de Windows en .NET Framework avanza a saltos de ~15,6 ms; Stopwatch es preciso.
// - FrameClock: un hilo que espera al refresco de pantalla (DwmFlush) y pide un fotograma.
//   Solo funciona mientras hay animación; parado no consume nada (espera bloqueada).
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace BarraJuegos
{
    static class Clock
    {
        static readonly Stopwatch sw = Stopwatch.StartNew();
        static readonly DateTime t0 = DateTime.Now;
        public static DateTime Now { get { return t0.AddTicks(sw.Elapsed.Ticks); } }
    }

    sealed class FrameClock : IDisposable
    {
        readonly Control owner;
        readonly Action tick;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Thread thread;
        volatile bool running, pending, disposed;
        volatile int periodUs = 16667;   // duración de un fotograma del monitor
        bool hiRes;

        public FrameClock(Control owner, Action tick)
        {
            this.owner = owner;
            this.tick = tick;
            RefreshRate(null);
            thread = new Thread(Loop) { IsBackground = true, Name = "GameBar fotogramas", Priority = ThreadPriority.AboveNormal };
            thread.Start();
        }

        public bool Running { get { return running; } }
        public int Hz { get { return (int)Math.Round(1000000.0 / periodUs); } }

        // frecuencia del monitor (null = principal)
        public void RefreshRate(string device)
        {
            int hz = 60;
            try
            {
                var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (EnumDisplaySettings(device, -1, ref dm) && dm.dmDisplayFrequency > 1) hz = dm.dmDisplayFrequency;
            }
            catch { }
            hz = Math.Max(30, Math.Min(360, hz));
            periodUs = 1000000 / hz;
        }

        public void Start()
        {
            if (running || disposed) return;
            running = true;
            wake.Set();
        }

        public void Stop() { running = false; }

        void Loop()
        {
            var sw = Stopwatch.StartNew();
            long last = 0;
            while (!disposed)
            {
                if (!running)
                {
                    if (hiRes) { try { timeEndPeriod(1); } catch { } hiRes = false; }
                    wake.WaitOne();
                    continue;
                }
                if (!hiRes) { try { timeBeginPeriod(1); } catch { } hiRes = true; }   // solo mientras anima

                bool synced = false;
                try { synced = DwmFlush() == 0; } catch { }
                // si DwmFlush vuelve enseguida (no hay nada que componer), se espera el resto del fotograma
                long minGap = periodUs * 85L / 100;
                long now = sw.ElapsedTicks * 1000000L / Stopwatch.Frequency;
                while (now - last < minGap)
                {
                    Thread.Sleep(1);
                    now = sw.ElapsedTicks * 1000000L / Stopwatch.Frequency;
                }
                last = now;
                if (!running || pending) continue;   // si la UI va atrasada no se acumulan fotogramas
                pending = true;
                try { owner.BeginInvoke((MethodInvoker)Fire); }
                catch { pending = false; Thread.Sleep(50); }
                GC.KeepAlive(synced);
            }
            if (hiRes) try { timeEndPeriod(1); } catch { }
        }

        void Fire()
        {
            pending = false;
            if (running && !disposed) tick();
        }

        public void Dispose()
        {
            disposed = true;
            running = false;
            wake.Set();
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    }
}

namespace BarraJuegos
{
    // registro pequeño de errores (registro.txt junto al programa; máx. ~64 KB)
    static class Log
    {
        static readonly object gate = new object();
        public static void Write(string msg)
        {
            try
            {
                lock (gate)
                {
                    string p = System.IO.Path.Combine(Program.BaseDir, "registro.txt");
                    var fi = new System.IO.FileInfo(p);
                    if (fi.Exists && fi.Length > 64 * 1024) System.IO.File.Delete(p);
                    System.IO.File.AppendAllText(p, System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + "\r\n");
                }
            }
            catch { }
        }
    }
}
