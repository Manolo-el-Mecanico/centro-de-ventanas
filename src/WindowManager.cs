using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace CentroDeVentanas
{
    public enum Zone
    {
        TopLeft,
        TopCenter,
        TopRight,
        MiddleLeft,
        Center,
        MiddleRight,
        BottomLeft,
        BottomCenter,
        BottomRight
    }

    public class WindowInfo
    {
        public IntPtr Handle;
        public string Title;
        public string ProcessName;
        public int RelX;
        public int RelY;
        public int Width;
        public int Height;
        public bool IsIconic;
        public bool IsTopMost;
        public bool IsMini;

        public string Detail
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                sb.Append(ProcessName);
                if (IsIconic)
                {
                    sb.Append(" · Minimizada");
                }
                else
                {
                    sb.Append(" · ");
                    sb.Append(Width);
                    sb.Append("×");
                    sb.Append(Height);
                    sb.Append(" · X:");
                    sb.Append(RelX);
                    sb.Append(" Y:");
                    sb.Append(RelY);
                }
                if (IsMini) sb.Append(" · MINI");
                if (IsTopMost) sb.Append(" · Siempre visible");
                return sb.ToString();
            }
        }
    }

    public class WindowManager
    {
        private class MiniState
        {
            public RECT PrevVisual;
            public bool PrevTopMost;
            public uint Pid;
            public long ProcessStartTicks;
            // Estado original de la ventana (maximizada/minimizada/normal) para restaurarla exactamente.
            public int ShowCmd;
        }

        private class PendingAction
        {
            public IntPtr Hwnd;
            public DateTime Due;
            public bool Mini;
            public bool Center;
        }

        private static readonly HashSet<string> ExcludedClasses = new HashSet<string>(StringComparer.Ordinal)
        {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "MultitaskingViewFrame",
            "ForegroundStaging", "XamlExplorerHostIslandWindow", "Windows.UI.Core.CoreWindow",
            "ApplicationManager_DesktopShellWindow", "SysShadow", "tooltips_class32", "IME",
            "MSCTFIME UI", "GDI+ Hook Window Class", "EdgeUiInputTopWndClass"
        };

        private readonly AppSettings settings;
        private readonly uint ownPid;
        private readonly Dictionary<IntPtr, MiniState> mini = new Dictionary<IntPtr, MiniState>();
        private readonly Dictionary<IntPtr, string> procCache = new Dictionary<IntPtr, string>();
        private readonly HashSet<IntPtr> known = new HashSet<IntPtr>();
        private readonly List<PendingAction> pending = new List<PendingAction>();
        private bool baselineReady;
        private int recoveredMiniCount;

        public WindowManager(AppSettings settings)
        {
            this.settings = settings;
            this.ownPid = (uint)Process.GetCurrentProcess().Id;
            RestorePersistedMiniStates();
        }

        /// <summary>Ventanas en modo mini recuperadas del archivo de estado al iniciar.</summary>
        public int RecoveredMiniCount
        {
            get { return recoveredMiniCount; }
        }

        // ------------------------------------------------------------------
        //  Persistencia del modo mini
        // ------------------------------------------------------------------

        private static string MiniStateFilePath
        {
            get { return Path.Combine(AppSettings.FolderPath, "mini-state.ini"); }
        }

        private static void GetProcessIdentity(IntPtr hwnd, out uint pid, out long startTicks)
        {
            pid = 0;
            startTicks = 0;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0) return;
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    startTicks = p.StartTime.ToUniversalTime().Ticks;
                }
            }
            catch
            {
                // Algunos procesos no permiten consultar la fecha de inicio.
            }
        }

        /// <summary>
        /// Devuelve la ventana a su estado original: maximizada, minimizada o normal.
        /// Para maximizada/minimizada se usa ShowWindow (fiable en todos los monitores);
        /// para el estado normal se restaura el rectángulo visible guardado.
        /// </summary>
        private static void RestoreOriginalState(IntPtr hwnd, MiniState st)
        {
            if (st.ShowCmd == Native.SW_SHOWMAXIMIZED)
            {
                Native.ShowWindow(hwnd, Native.SW_SHOWMAXIMIZED);
                return;
            }
            if (st.ShowCmd == Native.SW_SHOWMINIMIZED)
            {
                Native.ShowWindow(hwnd, Native.SW_SHOWMINIMIZED);
                return;
            }

            // Estado normal: comportamiento histórico (rectángulo visible con clamp al área de trabajo).
            RestoreForPlacement(hwnd);
            RECT work = GetWorkArea(hwnd);
            RECT target = ClampToWork(st.PrevVisual, work);
            SetVisualRect(hwnd, target);
        }

        private void RestorePersistedMiniStates()
        {
            try
            {
                if (!File.Exists(MiniStateFilePath)) return;

                string[] lines = File.ReadAllLines(MiniStateFilePath, Encoding.UTF8);
                Dictionary<IntPtr, MiniState> loaded = new Dictionary<IntPtr, MiniState>();

                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;

                    string[] parts = line.Split('|');
                    if (parts.Length < 8) continue;

                    long hwndValue;
                    uint pid;
                    long startTicks;
                    int left, top, right, bottom;
                    if (!long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out hwndValue)) continue;
                    if (!uint.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out pid)) continue;
                    if (!long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out startTicks)) continue;
                    if (!int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out left)) continue;
                    if (!int.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out top)) continue;
                    if (!int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out right)) continue;
                    if (!int.TryParse(parts[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out bottom)) continue;
                    if (right <= left || bottom <= top) continue;

                    IntPtr hwnd = new IntPtr(hwndValue);
                    if (!Native.IsWindow(hwnd)) continue;

                    uint actualPid;
                    long actualStart;
                    GetProcessIdentity(hwnd, out actualPid, out actualStart);
                    if (actualPid != pid) continue;
                    // Si no se pudo guardar la fecha de inicio, basta con el PID.
                    if (startTicks != 0 && actualStart != 0 && actualStart != startTicks) continue;

                    MiniState st = new MiniState();
                    st.PrevVisual = new RECT(left, top, right, bottom);
                    st.PrevTopMost = parts[7] == "1";
                    st.Pid = pid;
                    st.ProcessStartTicks = startTicks;

                    // Campo showCmd (formato nuevo). Las líneas antiguas de 8 campos se tratan
                    // como ventana normal: no hay estado maximizado/minimizado que restaurar,
                    // así que se conserva el comportamiento anterior.
                    st.ShowCmd = 0;
                    if (parts.Length >= 9)
                    {
                        int showCmd;
                        if (int.TryParse(parts[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out showCmd)) st.ShowCmd = showCmd;
                    }
                    loaded[hwnd] = st;
                }

                mini.Clear();
                foreach (KeyValuePair<IntPtr, MiniState> pair in loaded)
                    mini[pair.Key] = pair.Value;

                recoveredMiniCount = mini.Count;
                // Reescribe el archivo sin entradas caducadas (o lo borra si ya no queda ninguna).
                SaveMiniStates();
            }
            catch
            {
                // Si el archivo está dañado, se ignora y se empieza sin estados recuperados.
            }
        }

        private void SaveMiniStates()
        {
            try
            {
                if (mini.Count == 0)
                {
                    if (File.Exists(MiniStateFilePath)) File.Delete(MiniStateFilePath);
                    return;
                }

                List<string> lines = new List<string>();
                lines.Add("# Centro de Ventanas - estado del modo mini");
                lines.Add("# hwnd|pid|startTicks|left|top|right|bottom|topmost|showCmd");

                foreach (KeyValuePair<IntPtr, MiniState> pair in mini)
                {
                    MiniState st = pair.Value;
                    lines.Add(string.Join("|", new string[]
                    {
                        pair.Key.ToInt64().ToString(CultureInfo.InvariantCulture),
                        st.Pid.ToString(CultureInfo.InvariantCulture),
                        st.ProcessStartTicks.ToString(CultureInfo.InvariantCulture),
                        st.PrevVisual.Left.ToString(CultureInfo.InvariantCulture),
                        st.PrevVisual.Top.ToString(CultureInfo.InvariantCulture),
                        st.PrevVisual.Right.ToString(CultureInfo.InvariantCulture),
                        st.PrevVisual.Bottom.ToString(CultureInfo.InvariantCulture),
                        st.PrevTopMost ? "1" : "0",
                        st.ShowCmd.ToString(CultureInfo.InvariantCulture)
                    }));
                }

                Directory.CreateDirectory(AppSettings.FolderPath);
                string tempPath = MiniStateFilePath + ".tmp";
                File.WriteAllLines(tempPath, lines.ToArray(), Encoding.UTF8);
                if (File.Exists(MiniStateFilePath))
                    File.Replace(tempPath, MiniStateFilePath, null);
                else
                    File.Move(tempPath, MiniStateFilePath);
            }
            catch
            {
                // No es crítico: si no se puede guardar, el modo mini sigue funcionando en memoria.
            }
        }

        /// <summary>Fuerza el guardado del estado mini actual (por ejemplo, al cerrar la aplicación).</summary>
        public void FlushMiniStates()
        {
            SaveMiniStates();
        }

        // ------------------------------------------------------------------
        //  Enumeración
        // ------------------------------------------------------------------

        public List<WindowInfo> GetWindows()
        {
            List<WindowInfo> result = new List<WindowInfo>();

            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!Native.IsWindowVisible(h)) return true;
                if (Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero) return true;

                int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return true;
                if (IsCloaked(h)) return true;

                int len = Native.GetWindowTextLength(h);
                if (len <= 0) return true;
                StringBuilder sb = new StringBuilder(len + 2);
                Native.GetWindowText(h, sb, sb.Capacity);
                string title = sb.ToString().Trim();
                if (title.Length == 0) return true;

                string cls = GetClass(h);
                if (ExcludedClasses.Contains(cls)) return true;

                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if (pid == ownPid || pid == 0) return true;

                RECT wr;
                if (!Native.GetWindowRect(h, out wr)) return true;
                if (wr.Width <= 0 || wr.Height <= 0) return true;

                bool iconic = Native.IsIconic(h);
                RECT vis = iconic ? wr : GetVisualRect(h);
                RECT work = GetWorkArea(h);

                WindowInfo wi = new WindowInfo();
                wi.Handle = h;
                wi.Title = title;
                wi.ProcessName = GetProcessName(h, pid);
                wi.IsIconic = iconic;
                wi.IsMini = mini.ContainsKey(h);
                wi.IsTopMost = (ex & Native.WS_EX_TOPMOST) != 0;
                wi.Width = vis.Width;
                wi.Height = vis.Height;
                wi.RelX = vis.Left - work.Left;
                wi.RelY = vis.Top - work.Top;
                if (iconic)
                {
                    wi.Width = 0;
                    wi.Height = 0;
                }
                result.Add(wi);

                TrackNewWindow(h);
                return true;
            }, IntPtr.Zero);

            PruneDeadEntries();

            // La primera enumeración solo sirve de línea base: no actúa sobre ventanas existentes.
            baselineReady = true;
            return result;
        }

        private void TrackNewWindow(IntPtr h)
        {
            if (known.Contains(h)) return;
            known.Add(h);
            if (!baselineReady) return;

            if (settings.AutoMiniNew)
            {
                PendingAction p = new PendingAction();
                p.Hwnd = h;
                p.Due = DateTime.UtcNow.AddMilliseconds(550);
                p.Mini = true;
                pending.Add(p);
            }
            else if (settings.AutoCenterNew)
            {
                PendingAction p = new PendingAction();
                p.Hwnd = h;
                p.Due = DateTime.UtcNow.AddMilliseconds(550);
                p.Center = true;
                pending.Add(p);
            }
        }

        private void PruneDeadEntries()
        {
            List<IntPtr> dead = new List<IntPtr>();
            foreach (IntPtr h in known)
                if (!Native.IsWindow(h)) dead.Add(h);
            for (int i = 0; i < dead.Count; i++) known.Remove(dead[i]);

            dead.Clear();
            foreach (IntPtr h in procCache.Keys)
                if (!Native.IsWindow(h)) dead.Add(h);
            for (int i = 0; i < dead.Count; i++) procCache.Remove(dead[i]);

            dead.Clear();
            bool removedMini = false;
            foreach (IntPtr h in mini.Keys)
                if (!Native.IsWindow(h)) dead.Add(h);
            for (int i = 0; i < dead.Count; i++)
            {
                mini.Remove(dead[i]);
                removedMini = true;
            }
            if (removedMini) SaveMiniStates();

            for (int i = pending.Count - 1; i >= 0; i--)
                if (!Native.IsWindow(pending[i].Hwnd)) pending.RemoveAt(i);
        }

        private static string GetClass(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(256);
            Native.GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }

        private string GetProcessName(IntPtr h, uint pid)
        {
            string name;
            if (procCache.TryGetValue(h, out name)) return name;
            try
            {
                name = Process.GetProcessById((int)pid).ProcessName;
            }
            catch
            {
                name = "aplicación";
            }
            procCache[h] = name;
            return name;
        }

        public static bool IsCloaked(IntPtr h)
        {
            int cloaked;
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out cloaked, sizeof(int)) != 0) return false;
            return cloaked != 0;
        }

        // ------------------------------------------------------------------
        //  Acciones automáticas sobre ventanas nuevas
        // ------------------------------------------------------------------

        public void ClearPending()
        {
            pending.Clear();
        }

        public bool ProcessPending(out string message)
        {
            message = null;
            if (pending.Count == 0) return false;
            bool acted = false;
            DateTime now = DateTime.UtcNow;
            for (int i = 0; i < pending.Count; i++)
            {
                PendingAction p = pending[i];
                if (p.Due > now) continue;
                pending.RemoveAt(i);
                i--;
                if (!Native.IsWindow(p.Hwnd) || !Native.IsWindowVisible(p.Hwnd) || IsCloaked(p.Hwnd)) continue;
                string title = GetTitle(p.Hwnd);
                if (p.Mini)
                {
                    if (ActivateMini(p.Hwnd))
                    {
                        message = "Modo mini automático: «" + Shorten(title) + "»";
                        acted = true;
                    }
                }
                else if (p.Center)
                {
                    if (Align(p.Hwnd, Zone.Center))
                    {
                        message = "Centrada automáticamente: «" + Shorten(title) + "»";
                        acted = true;
                    }
                }
            }
            return acted;
        }

        // ------------------------------------------------------------------
        //  Utilidades de geometría
        // ------------------------------------------------------------------

        public static RECT GetVisualRect(IntPtr hwnd)
        {
            RECT r;
            if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(RECT))) == 0
                && r.Width > 0 && r.Height > 0)
            {
                return r;
            }
            Native.GetWindowRect(hwnd, out r);
            return r;
        }

        public static RECT GetWorkArea(IntPtr hwnd)
        {
            IntPtr mon = Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST);
            if (mon != IntPtr.Zero)
            {
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (Native.GetMonitorInfo(mon, ref mi)) return mi.rcWork;
            }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            return new RECT(wa.Left, wa.Top, wa.Right, wa.Bottom);
        }

        /// <summary>Coloca la parte visible de la ventana en el rectángulo indicado.</summary>
        public static void SetVisualRect(IntPtr hwnd, RECT target)
        {
            RECT w, v;
            if (!Native.GetWindowRect(hwnd, out w)) return;
            if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out v, Marshal.SizeOf(typeof(RECT))) != 0
                || v.Width <= 0 || v.Height <= 0)
            {
                v = w;
            }
            int dxL = v.Left - w.Left;
            int dyT = v.Top - w.Top;
            int dxR = w.Right - v.Right;
            int dyB = w.Bottom - v.Bottom;
            int ww = (target.Right - target.Left) + dxL + dxR;
            int wh = (target.Bottom - target.Top) + dyT + dyB;
            if (ww < 1) ww = 1;
            if (wh < 1) wh = 1;
            Native.SetWindowPos(hwnd, IntPtr.Zero, target.Left - dxL, target.Top - dyT, ww, wh,
                Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        }

        private static RECT ClampToWork(RECT target, RECT work)
        {
            int w = target.Width;
            int h = target.Height;
            if (w > work.Width) w = work.Width;
            if (h > work.Height) h = work.Height;
            int x = target.Left;
            int y = target.Top;
            if (x + w > work.Right) x = work.Right - w;
            if (x < work.Left) x = work.Left;
            if (y + h > work.Bottom) y = work.Bottom - h;
            if (y < work.Top) y = work.Top;
            return new RECT(x, y, x + w, y + h);
        }

        private static void RestoreForPlacement(IntPtr hwnd)
        {
            if (Native.IsIconic(hwnd)) Native.ShowWindow(hwnd, Native.SW_RESTORE);
            if (Native.IsZoomed(hwnd)) Native.ShowWindow(hwnd, Native.SW_RESTORE);
        }

        public static bool IsTopMost(IntPtr hwnd)
        {
            return (Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) != 0;
        }

        public static void SetTopMost(IntPtr hwnd, bool on)
        {
            Native.SetWindowPos(hwnd, on ? Native.HWND_TOPMOST : Native.HWND_NOTOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        public static string GetTitle(IntPtr hwnd)
        {
            int len = Native.GetWindowTextLength(hwnd);
            if (len <= 0) return string.Empty;
            StringBuilder sb = new StringBuilder(len + 2);
            Native.GetWindowText(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }

        public static string Shorten(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            if (s.Length <= 38) return s;
            return s.Substring(0, 36) + "…";
        }

        // ------------------------------------------------------------------
        //  Alineación y centrado (sin cambiar el tamaño)
        // ------------------------------------------------------------------

        public bool Align(IntPtr hwnd, Zone anchor)
        {
            if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return false;
            RestoreForPlacement(hwnd);
            RECT work = GetWorkArea(hwnd);
            RECT v = GetVisualRect(hwnd);
            int w = v.Width;
            int h = v.Height;
            if (w < 1) w = 1;
            if (h < 1) h = 1;
            int m = settings.Margin;
            int x;
            int y;

            switch (anchor)
            {
                case Zone.TopLeft:
                    x = work.Left + m; y = work.Top + m; break;
                case Zone.TopCenter:
                    x = work.Left + (work.Width - w) / 2; y = work.Top + m; break;
                case Zone.TopRight:
                    x = work.Right - m - w; y = work.Top + m; break;
                case Zone.MiddleLeft:
                    x = work.Left + m; y = work.Top + (work.Height - h) / 2; break;
                case Zone.MiddleRight:
                    x = work.Right - m - w; y = work.Top + (work.Height - h) / 2; break;
                case Zone.BottomLeft:
                    x = work.Left + m; y = work.Bottom - m - h; break;
                case Zone.BottomCenter:
                    x = work.Left + (work.Width - w) / 2; y = work.Bottom - m - h; break;
                case Zone.BottomRight:
                    x = work.Right - m - w; y = work.Bottom - m - h; break;
                default: // Center
                    x = work.Left + (work.Width - w) / 2; y = work.Top + (work.Height - h) / 2; break;
            }

            SetVisualRect(hwnd, new RECT(x, y, x + w, y + h));
            return true;
        }

        // ------------------------------------------------------------------
        //  Mitades y posición exacta (cambian el tamaño: salen del modo mini)
        // ------------------------------------------------------------------

        private MiniState RemoveMiniState(IntPtr hwnd)
        {
            MiniState st;
            if (mini.TryGetValue(hwnd, out st))
            {
                mini.Remove(hwnd);
                return st;
            }
            return null;
        }

        public bool SnapHalf(IntPtr hwnd, bool left)
        {
            if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return false;
            RestoreForPlacement(hwnd);
            RECT work = GetWorkArea(hwnd);
            int half = work.Width / 2;
            RECT target = left
                ? new RECT(work.Left, work.Top, work.Left + half, work.Bottom)
                : new RECT(work.Right - half, work.Top, work.Right, work.Bottom);
            MiniState st = RemoveMiniState(hwnd);
            SetVisualRect(hwnd, target);
            if (st != null)
            {
                SetTopMost(hwnd, st.PrevTopMost);
                SaveMiniStates();
            }
            return true;
        }

        public bool ApplyExact(IntPtr hwnd, int relX, int relY, int width, int height)
        {
            if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return false;
            if (width < 50) width = 50;
            if (height < 50) height = 50;
            RestoreForPlacement(hwnd);
            RECT work = GetWorkArea(hwnd);
            RECT target = new RECT(work.Left + relX, work.Top + relY, work.Left + relX + width, work.Top + relY + height);
            MiniState st = RemoveMiniState(hwnd);
            SetVisualRect(hwnd, target);
            if (st != null)
            {
                SetTopMost(hwnd, st.PrevTopMost);
                SaveMiniStates();
            }
            return true;
        }

        // ------------------------------------------------------------------
        //  Modo mini
        // ------------------------------------------------------------------

        public bool IsMini(IntPtr hwnd)
        {
            return mini.ContainsKey(hwnd);
        }

        public bool ToggleMini(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return false;
            if (mini.ContainsKey(hwnd)) return DeactivateMini(hwnd);
            return ActivateMini(hwnd);
        }

        public bool ActivateMini(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return false;
            if (mini.ContainsKey(hwnd))
            {
                ResizeMini(hwnd);
                return true;
            }

            // Capturar el estado original (maximizada/minimizada/normal) ANTES de
            // RestoreForPlacement, que lo destruye al restaurar la ventana.
            WINDOWPLACEMENT original = new WINDOWPLACEMENT();
            original.length = Marshal.SizeOf(typeof(WINDOWPLACEMENT));
            bool hasPlacement = Native.GetWindowPlacement(hwnd, ref original);

            RestoreForPlacement(hwnd);
            RECT work = GetWorkArea(hwnd);
            RECT cur = GetVisualRect(hwnd);
            bool wasTop = IsTopMost(hwnd);

            int w = Math.Min(settings.MiniWidth, work.Width);
            int h = Math.Min(settings.MiniHeight, work.Height);
            int x, y;
            if (settings.MiniCenter)
            {
                x = work.Left + (work.Width - w) / 2;
                y = work.Top + (work.Height - h) / 2;
            }
            else
            {
                x = cur.Left;
                y = cur.Top;
            }
            RECT target = ClampToWork(new RECT(x, y, x + w, y + h), work);

            MiniState st = new MiniState();
            st.PrevVisual = cur;
            st.PrevTopMost = wasTop;
            GetProcessIdentity(hwnd, out st.Pid, out st.ProcessStartTicks);
            st.ShowCmd = hasPlacement ? original.showCmd : 0;
            mini[hwnd] = st;

            SetVisualRect(hwnd, target);
            if (settings.MiniTopMost) SetTopMost(hwnd, true);
            SaveMiniStates();
            return true;
        }

        public bool DeactivateMini(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return false;
            MiniState st = RemoveMiniState(hwnd);
            if (st == null) return false;

            RestoreOriginalState(hwnd, st);
            SetTopMost(hwnd, st.PrevTopMost);
            SaveMiniStates();
            return true;
        }

        /// <summary>Reaplica el tamaño mini configurado a una ventana que ya está en modo mini.</summary>
        public void ResizeMini(IntPtr hwnd)
        {
            if (!mini.ContainsKey(hwnd) || !Native.IsWindow(hwnd)) return;
            RestoreForPlacement(hwnd);
            RECT work = GetWorkArea(hwnd);
            RECT cur = GetVisualRect(hwnd);
            int w = Math.Min(settings.MiniWidth, work.Width);
            int h = Math.Min(settings.MiniHeight, work.Height);
            int x, y;
            if (settings.MiniCenter)
            {
                x = work.Left + (work.Width - w) / 2;
                y = work.Top + (work.Height - h) / 2;
            }
            else
            {
                x = cur.Left;
                y = cur.Top;
            }
            SetVisualRect(hwnd, ClampToWork(new RECT(x, y, x + w, y + h), work));
        }

        // ------------------------------------------------------------------
        //  Primer plano
        // ------------------------------------------------------------------

        public static void BringToFront(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return;
            if (Native.IsIconic(hwnd)) Native.ShowWindow(hwnd, Native.SW_RESTORE);
            else Native.ShowWindow(hwnd, Native.SW_SHOW);

            IntPtr fg = Native.GetForegroundWindow();
            uint dummy;
            uint fgThread = Native.GetWindowThreadProcessId(fg, out dummy);
            uint curThread = Native.GetCurrentThreadId();
            uint targetThread = Native.GetWindowThreadProcessId(hwnd, out dummy);
            bool attachedFg = false;
            bool attachedTarget = false;
            if (fgThread != 0 && fgThread != curThread)
                attachedFg = Native.AttachThreadInput(curThread, fgThread, true);
            if (targetThread != 0 && targetThread != curThread && targetThread != fgThread)
                attachedTarget = Native.AttachThreadInput(curThread, targetThread, true);
            try
            {
                Native.BringWindowToTop(hwnd);
                Native.SetForegroundWindow(hwnd);
            }
            finally
            {
                if (attachedTarget) Native.AttachThreadInput(curThread, targetThread, false);
                if (attachedFg) Native.AttachThreadInput(curThread, fgThread, false);
            }
        }
    }
}
