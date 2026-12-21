using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace CentroDeVentanas
{
    public partial class MainForm
    {
        private bool loading;
        private bool updatingList;
        private bool exiting;
        private bool balloonShown;
        private string lastSignature = "";
        private string lastStatusText = "Listo";
        private readonly Dictionary<int, string> registeredHotkeys = new Dictionary<int, string>();
        private List<string> hotkeyErrors = new List<string>();
        private Timer refreshTimer;
        private IntPtr lastExternalForeground = IntPtr.Zero;
        private IntPtr trayTarget = IntPtr.Zero;

        // ------------------------------------------------------------------
        //  Bandeja del sistema, temporizador y arranque
        // ------------------------------------------------------------------

        private void SetupTrayAndTimer()
        {
            trayMenu = new ContextMenuStrip();
            ToolStripMenuItem miOpen = new ToolStripMenuItem("Abrir panel");
            miOpen.Font = new Font(trayMenu.Font, FontStyle.Bold);
            miOpen.Click += delegate { ShowPanel(); };
            trayMenu.Items.Add(miOpen);
            trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miCenter = new ToolStripMenuItem("Centrar ventana activa");
            miCenter.Click += delegate { TrayAction(1); };
            trayMenu.Items.Add(miCenter);

            ToolStripMenuItem miMini = new ToolStripMenuItem("Activar / quitar modo mini");
            miMini.Click += delegate { TrayAction(2); };
            trayMenu.Items.Add(miMini);

            trayMenu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem miExit = new ToolStripMenuItem("Salir");
            miExit.Click += delegate { ExitApp(); };
            trayMenu.Items.Add(miExit);

            trayIcon = new NotifyIcon();
            trayIcon.Icon = appIcon != null ? appIcon : SystemIcons.Application;
            trayIcon.Text = "Centro de Ventanas";
            trayIcon.ContextMenuStrip = trayMenu;
            trayIcon.Visible = true;
            trayIcon.DoubleClick += delegate { ShowPanel(); };
            trayIcon.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Right) CaptureTrayTarget();
            };

            refreshTimer = new Timer();
            refreshTimer.Interval = 800;
            refreshTimer.Tick += delegate { OnRefreshTick(); };
            refreshTimer.Start();
        }

        private void CaptureTrayTarget()
        {
            IntPtr fg = Native.GetForegroundWindow();
            uint pid;
            Native.GetWindowThreadProcessId(fg, out pid);
            if (fg != IntPtr.Zero && pid != ownPid && pid != 0 && Native.IsWindow(fg) && Native.IsWindowVisible(fg))
            {
                trayTarget = fg;
                lastExternalForeground = fg;
            }
            else if (lastExternalForeground != IntPtr.Zero && Native.IsWindow(lastExternalForeground) && Native.IsWindowVisible(lastExternalForeground))
            {
                trayTarget = lastExternalForeground;
            }
            else
            {
                trayTarget = IntPtr.Zero;
            }
        }

        private void TrayAction(int id)
        {
            if (trayTarget != IntPtr.Zero && Native.IsWindow(trayTarget))
                ApplyHotkeyToTarget(id, trayTarget);
            else
                HandleHotkey(id);

            if (!Visible && trayIcon != null)
            {
                try { trayIcon.ShowBalloonTip(1500, "Centro de Ventanas", lastStatusText, ToolTipIcon.None); }
                catch { }
            }
        }

        private void LoadSettingsIntoUi()
        {
            loading = true;
            numMiniW.Value = ClampDecimal(settings.MiniWidth, numMiniW.Minimum, numMiniW.Maximum);
            numMiniH.Value = ClampDecimal(settings.MiniHeight, numMiniH.Minimum, numMiniH.Maximum);
            chkMiniCenter.Checked = settings.MiniCenter;
            chkMiniTopMost.Checked = settings.MiniTopMost;
            numMargin.Value = ClampDecimal(settings.Margin, numMargin.Minimum, numMargin.Maximum);
            chkAutoCenter.Checked = settings.AutoCenterNew;
            chkAutoMini.Checked = settings.AutoMiniNew;
            chkCloseToTray.Checked = settings.CloseToTray;
            chkStartMin.Checked = settings.StartMinimized;
            chkNumPad.Checked = settings.NumpadHotkeys;
            hkCenter.Hotkey = settings.HotkeyCenter;
            hkMini.Hotkey = settings.HotkeyMini;
            chkStartup.Checked = AppSettings.IsStartupEnabled();
            loading = false;

            UpdateHotkeyInfo();
            UpdateSelectionUi();
        }

        private static decimal ClampDecimal(int value, decimal min, decimal max)
        {
            decimal d = value;
            if (d < min) return min;
            if (d > max) return max;
            return d;
        }

        private void SetStatus(string text)
        {
            lastStatusText = text;
            if (lblStatus != null) lblStatus.Text = text;
        }

        // ------------------------------------------------------------------
        //  Refresco y dibujo de la lista
        // ------------------------------------------------------------------

        private void OnRefreshTick()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                uint pid;
                Native.GetWindowThreadProcessId(fg, out pid);
                if (pid != ownPid && pid != 0 && Native.IsWindow(fg) && Native.IsWindowVisible(fg))
                    lastExternalForeground = fg;
            }

            RefreshNow(false);

            string msg;
            if (manager.ProcessPending(out msg))
            {
                SetStatus(msg);
                RefreshNow(true);
            }
        }

        private void RefreshNow(bool force)
        {
            List<WindowInfo> wins = manager.GetWindows();
            string sig = BuildSignature(wins);
            if (force || sig != lastSignature)
            {
                lastSignature = sig;
                RebuildList(wins);
            }
        }

        private static string BuildSignature(List<WindowInfo> wins)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < wins.Count; i++)
            {
                WindowInfo w = wins[i];
                sb.Append(w.Handle.ToInt64()).Append('|').Append(w.Title).Append('|').Append(w.Detail).Append('\n');
            }
            return sb.ToString();
        }

        private void RebuildList(List<WindowInfo> wins)
        {
            IntPtr sel = SelectedHwnd();
            updatingList = true;
            lstWindows.BeginUpdate();
            try
            {
                lstWindows.Items.Clear();
                int selIdx = -1;
                for (int i = 0; i < wins.Count; i++)
                {
                    lstWindows.Items.Add(wins[i]);
                    if (wins[i].Handle == sel) selIdx = i;
                }
                if (selIdx >= 0) lstWindows.SelectedIndex = selIdx;
            }
            finally
            {
                lstWindows.EndUpdate();
                updatingList = false;
            }
            lblEmpty.Visible = wins.Count == 0;
            UpdateSelectionUi();
            EnsurePanelOnTop();
        }

        private void EnsurePanelOnTop()
        {
            if (!Visible || !IsHandleCreated) return;
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            EnsurePanelOnTop();
        }

        private void lstWindows_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= lstWindows.Items.Count) return;
            WindowInfo w = lstWindows.Items[e.Index] as WindowInfo;
            if (w == null) return;

            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color bg = selected ? Color.FromArgb(219, 234, 254) : Color.White;

            using (SolidBrush b = new SolidBrush(bg))
                e.Graphics.FillRectangle(b, e.Bounds);

            if (selected)
            {
                using (SolidBrush ab = new SolidBrush(Accent))
                    e.Graphics.FillRectangle(ab, e.Bounds.Left, e.Bounds.Top, 4, e.Bounds.Height);
            }

            using (Pen p = new Pen(Color.FromArgb(234, 238, 245)))
                e.Graphics.DrawLine(p, e.Bounds.Left + 12, e.Bounds.Bottom - 1, e.Bounds.Right - 10, e.Bounds.Bottom - 1);

            Rectangle titleRect = new Rectangle(e.Bounds.Left + 14, e.Bounds.Top + 3, e.Bounds.Width - 26, 23);
            Rectangle detailRect = new Rectangle(e.Bounds.Left + 14, e.Bounds.Top + 24, e.Bounds.Width - 26, 18);
            Color titleColor = selected ? Color.FromArgb(17, 40, 90) : TextDark;
            Color detailColor = selected ? Color.FromArgb(45, 82, 150) : TextMuted;

            const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix
                | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(e.Graphics, w.Title, fontTitle, titleRect, titleColor, flags);
            TextRenderer.DrawText(e.Graphics, w.Detail, fontDetail, detailRect, detailColor, flags);
        }

        private WindowInfo SelectedInfo()
        {
            return lstWindows.SelectedItem as WindowInfo;
        }

        private IntPtr SelectedHwnd()
        {
            WindowInfo w = SelectedInfo();
            return w != null ? w.Handle : IntPtr.Zero;
        }

        private void lstWindows_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateSelectionUi();
            if (!updatingList) LoadGeometryFromSelected();
        }

        private void UpdateSelectionUi()
        {
            WindowInfo info = SelectedInfo();
            bool has = info != null;

            for (int i = 0; i < actionButtons.Count; i++)
                actionButtons[i].Enabled = has;

            if (!has)
            {
                btnTopMost.Text = "Siempre visible";
                btnMini.Text = "Activar modo mini";
                return;
            }

            btnTopMost.Text = info.IsTopMost ? "Quitar siempre visible" : "Siempre visible";
            btnMini.Text = info.IsMini ? "Restaurar tamaño original" : "Activar modo mini";
        }

        private void LoadGeometryFromSelected()
        {
            WindowInfo info = SelectedInfo();
            if (info == null) return;
            if (info.IsIconic)
            {
                SetStatus("La ventana está minimizada; restáurala para leer su posición.");
                return;
            }
            numX.Value = ClampDecimal(info.RelX, numX.Minimum, numX.Maximum);
            numY.Value = ClampDecimal(info.RelY, numY.Minimum, numY.Maximum);
            numW.Value = ClampDecimal(Math.Max(50, info.Width), numW.Minimum, numW.Maximum);
            numH.Value = ClampDecimal(Math.Max(50, info.Height), numH.Minimum, numH.Maximum);
        }

        // ------------------------------------------------------------------
        //  Acciones sobre la ventana seleccionada
        // ------------------------------------------------------------------

        private static string ZoneDoneMessage(Zone zone)
        {
            switch (zone)
            {
                case Zone.TopLeft: return "Alineada arriba a la izquierda";
                case Zone.TopCenter: return "Alineada arriba al centro";
                case Zone.TopRight: return "Alineada arriba a la derecha";
                case Zone.MiddleLeft: return "Alineada a la izquierda";
                case Zone.MiddleRight: return "Alineada a la derecha";
                case Zone.BottomLeft: return "Alineada abajo a la izquierda";
                case Zone.BottomCenter: return "Alineada abajo al centro";
                case Zone.BottomRight: return "Alineada abajo a la derecha";
                default: return "Centrada";
            }
        }

        private void AlignSelected(Zone zone)
        {
            IntPtr h = SelectedHwnd();
            if (h == IntPtr.Zero) return;
            PerformAlign(h, zone);
        }

        private void PerformAlign(IntPtr h, Zone zone)
        {
            string title = WindowManager.Shorten(WindowManager.GetTitle(h));
            if (!manager.Align(h, zone)) return;
            SetStatus(ZoneDoneMessage(zone) + ": «" + title + "»");
            RefreshNow(true);
            LoadGeometryFromSelected();
        }

        private void BringSelectedToFront()
        {
            WindowInfo info = SelectedInfo();
            if (info == null) return;
            WindowManager.BringToFront(info.Handle);
            SetStatus("En primer plano: «" + WindowManager.Shorten(info.Title) + "»");
            RefreshNow(true);
        }

        private void ToggleTopMostSelected()
        {
            IntPtr h = SelectedHwnd();
            if (h == IntPtr.Zero) return;
            bool now = WindowManager.IsTopMost(h);
            WindowManager.SetTopMost(h, !now);
            string title = WindowManager.Shorten(WindowManager.GetTitle(h));
            SetStatus((!now ? "Siempre visible activado: «" : "Siempre visible desactivado: «") + title + "»");
            RefreshNow(true);
        }

        private void SnapHalfSelected(bool left)
        {
            IntPtr h = SelectedHwnd();
            if (h == IntPtr.Zero) return;
            string title = WindowManager.Shorten(WindowManager.GetTitle(h));
            if (!manager.SnapHalf(h, left)) return;
            SetStatus((left ? "Mitad izquierda: «" : "Mitad derecha: «") + title + "»");
            RefreshNow(true);
            LoadGeometryFromSelected();
        }

        private void ToggleMiniSelected()
        {
            IntPtr h = SelectedHwnd();
            if (h == IntPtr.Zero) return;
            string title = WindowManager.Shorten(WindowManager.GetTitle(h));
            bool wasMini = manager.IsMini(h);
            if (!manager.ToggleMini(h)) return;
            if (wasMini)
                SetStatus("Tamaño original restaurado: «" + title + "»");
            else
                SetStatus("Modo mini activado (" + settings.MiniWidth + "×" + settings.MiniHeight + "): «" + title + "»");
            RefreshNow(true);
            LoadGeometryFromSelected();
        }

        private void ReadSelectedGeometry()
        {
            WindowInfo info = SelectedInfo();
            if (info == null) return;
            if (info.IsIconic)
            {
                SetStatus("La ventana está minimizada; restáurala para leer su posición.");
                return;
            }
            numX.Value = ClampDecimal(info.RelX, numX.Minimum, numX.Maximum);
            numY.Value = ClampDecimal(info.RelY, numY.Minimum, numY.Maximum);
            numW.Value = ClampDecimal(Math.Max(50, info.Width), numW.Minimum, numW.Maximum);
            numH.Value = ClampDecimal(Math.Max(50, info.Height), numH.Minimum, numH.Maximum);
            SetStatus("Posición y tamaño leídos de la ventana seleccionada.");
        }

        private void ApplyExactSelected()
        {
            IntPtr h = SelectedHwnd();
            if (h == IntPtr.Zero) return;
            string title = WindowManager.Shorten(WindowManager.GetTitle(h));
            int x = (int)numX.Value;
            int y = (int)numY.Value;
            int w = (int)numW.Value;
            int hgt = (int)numH.Value;
            if (!manager.ApplyExact(h, x, y, w, hgt)) return;
            SetStatus("Posición y tamaño aplicados: «" + title + "»");
            RefreshNow(true);
            LoadGeometryFromSelected();
        }

        // ------------------------------------------------------------------
        //  Ajustes: modo mini, margen, comportamiento, sistema
        // ------------------------------------------------------------------

        private void MiniSizeChanged()
        {
            if (loading) return;
            settings.MiniWidth = (int)numMiniW.Value;
            settings.MiniHeight = (int)numMiniH.Value;
            settings.Save();
            IntPtr h = SelectedHwnd();
            if (h != IntPtr.Zero && manager.IsMini(h))
            {
                manager.ResizeMini(h);
                RefreshNow(true);
                LoadGeometryFromSelected();
            }
        }

        private void MiniCenterChanged()
        {
            if (loading) return;
            settings.MiniCenter = chkMiniCenter.Checked;
            settings.Save();
        }

        private void MiniTopMostChanged()
        {
            if (loading) return;
            settings.MiniTopMost = chkMiniTopMost.Checked;
            settings.Save();
            IntPtr h = SelectedHwnd();
            if (h != IntPtr.Zero && manager.IsMini(h))
            {
                WindowManager.SetTopMost(h, settings.MiniTopMost);
                RefreshNow(true);
            }
        }

        private void AlignMarginChanged()
        {
            if (loading) return;
            settings.Margin = (int)numMargin.Value;
            settings.Save();
        }

        private void AutoBehaviorChanged()
        {
            if (loading) return;
            settings.AutoCenterNew = chkAutoCenter.Checked;
            settings.AutoMiniNew = chkAutoMini.Checked;
            settings.Save();
            manager.ClearPending();
            SetStatus("Comportamiento automático actualizado (solo afecta a ventanas nuevas).");
        }

        private void StartupChanged()
        {
            if (loading) return;
            bool want = chkStartup.Checked;
            if (!AppSettings.SetStartup(want))
            {
                loading = true;
                chkStartup.Checked = !want;
                loading = false;
                MessageBox.Show(this, "No se pudo modificar el inicio automático con Windows.", "Centro de Ventanas",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SetStatus(want ? "Se iniciará automáticamente con Windows." : "Inicio automático con Windows desactivado.");
        }

        private void CloseToTrayChanged()
        {
            if (loading) return;
            settings.CloseToTray = chkCloseToTray.Checked;
            settings.Save();
        }

        private void StartMinimizedChanged()
        {
            if (loading) return;
            settings.StartMinimized = chkStartMin.Checked;
            settings.Save();
        }

        // ------------------------------------------------------------------
        //  Atajos globales
        // ------------------------------------------------------------------

        private void NumpadChanged()
        {
            if (loading) return;
            settings.NumpadHotkeys = chkNumPad.Checked;
            settings.Save();
            RegisterHotkeys();
            UpdateHotkeyInfo();
            SetStatus("Atajos actualizados.");
        }

        private void HotkeyBoxChanged()
        {
            if (loading) return;
            lblHotkeyStatus.Text = "Cambios sin aplicar: pulsa «Aplicar atajos».";
            lblHotkeyStatus.ForeColor = WarnColor;
        }

        private void ApplyHotkeys()
        {
            settings.HotkeyCenter = hkCenter.Hotkey;
            settings.HotkeyMini = hkMini.Hotkey;
            settings.NumpadHotkeys = chkNumPad.Checked;
            settings.Save();
            RegisterHotkeys();
            UpdateHotkeyInfo();
            SetStatus("Atajos aplicados.");
        }

        private void ResetHotkeys()
        {
            loading = true;
            hkCenter.Hotkey = new Hotkey(HotMods.Ctrl | HotMods.Alt, Keys.C);
            hkMini.Hotkey = new Hotkey(HotMods.Ctrl | HotMods.Alt, Keys.E);
            chkNumPad.Checked = true;
            loading = false;
            ApplyHotkeys();
        }

        private void RegisterHotkeys()
        {
            UnregisterHotkeys();
            hotkeyErrors = new List<string>();

            if (settings.HotkeyCenter.IsValid)
                RegisterOne(1, settings.HotkeyCenter, "Centrar (" + settings.HotkeyCenter + ")");
            if (settings.HotkeyMini.IsValid)
                RegisterOne(2, settings.HotkeyMini, "Modo mini (" + settings.HotkeyMini + ")");
            if (settings.NumpadHotkeys)
            {
                for (int n = 1; n <= 9; n++)
                {
                    Hotkey hk = new Hotkey(HotMods.Ctrl | HotMods.Alt, Keys.NumPad0 + n);
                    RegisterOne(100 + n, hk, "Alinear zona " + n + " (" + hk + ")");
                }
            }
            UpdateHotkeyStatus();
            UpdateHotkeyInfo();
        }

        private void RegisterOne(int id, Hotkey hk, string description)
        {
            uint mods = (uint)hk.Mods | Native.MOD_NOREPEAT;
            uint vk = (uint)hk.Key;
            if (Native.RegisterHotKey(Handle, id, mods, vk))
                registeredHotkeys[id] = description;
            else
                hotkeyErrors.Add(description);
        }

        private void UnregisterHotkeys()
        {
            foreach (int id in registeredHotkeys.Keys)
            {
                Native.UnregisterHotKey(Handle, id);
            }
            registeredHotkeys.Clear();
        }

        private void UpdateHotkeyStatus()
        {
            if (lblHotkeyStatus == null) return;
            if (hotkeyErrors.Count > 0)
            {
                lblHotkeyStatus.Text = "No se pudo registrar (quizá lo use otra app): " + string.Join("; ", hotkeyErrors.ToArray()) + ". Prueba otra combinación.";
                lblHotkeyStatus.ForeColor = WarnColor;
            }
            else if (registeredHotkeys.Count == 0)
            {
                lblHotkeyStatus.Text = "No hay atajos activos.";
                lblHotkeyStatus.ForeColor = WarnColor;
            }
            else
            {
                lblHotkeyStatus.Text = "Atajos activos (" + registeredHotkeys.Count + ").";
                lblHotkeyStatus.ForeColor = OkColor;
            }
        }

        private void UpdateHotkeyInfo()
        {
            if (lblHotkeyInfo == null) return;
            List<string> parts = new List<string>();
            if (settings.HotkeyCenter.IsValid) parts.Add(settings.HotkeyCenter + " centrar");
            if (settings.HotkeyMini.IsValid) parts.Add(settings.HotkeyMini + " modo mini");
            if (settings.NumpadHotkeys) parts.Add("Ctrl+Alt+1…9 alinear");
            string first = parts.Count > 0 ? "Atajos globales:  " + string.Join("  ·  ", parts.ToArray()) : "Sin atajos globales configurados.";
            lblHotkeyInfo.Text = first + "\r\nActúan sobre la ventana activa (o sobre la seleccionada si este panel está en primer plano).";
        }

        private static Zone NumpadZone(int n)
        {
            switch (n)
            {
                case 7: return Zone.TopLeft;
                case 8: return Zone.TopCenter;
                case 9: return Zone.TopRight;
                case 4: return Zone.MiddleLeft;
                case 6: return Zone.MiddleRight;
                case 1: return Zone.BottomLeft;
                case 2: return Zone.BottomCenter;
                case 3: return Zone.BottomRight;
                default: return Zone.Center;
            }
        }

        private IntPtr GetHotkeyTarget(out string failure)
        {
            failure = null;
            IntPtr fg = Native.GetForegroundWindow();
            uint pid = 0;
            if (fg != IntPtr.Zero) Native.GetWindowThreadProcessId(fg, out pid);

            if (fg != IntPtr.Zero && pid != ownPid && pid != 0 && Native.IsWindow(fg))
            {
                lastExternalForeground = fg;
                return fg;
            }

            // El panel (o un menú propio) está en primer plano.
            if (Visible && fg == Handle)
            {
                IntPtr sel = SelectedHwnd();
                if (sel == IntPtr.Zero) failure = "Selecciona una ventana en la lista o activa otra ventana antes de usar el atajo.";
                return sel;
            }

            if (lastExternalForeground != IntPtr.Zero && Native.IsWindow(lastExternalForeground) && Native.IsWindowVisible(lastExternalForeground))
                return lastExternalForeground;

            IntPtr selected = SelectedHwnd();
            if (selected == IntPtr.Zero) failure = "No hay ninguna ventana activa sobre la que actuar.";
            return selected;
        }

        private void HandleHotkey(int id)
        {
            string failure;
            IntPtr target = GetHotkeyTarget(out failure);
            if (target == IntPtr.Zero)
            {
                if (failure != null) SetStatus(failure);
                return;
            }
            ApplyHotkeyToTarget(id, target);
        }

        private void ApplyHotkeyToTarget(int id, IntPtr target)
        {
            if (target == IntPtr.Zero || !Native.IsWindow(target)) return;
            string title = WindowManager.Shorten(WindowManager.GetTitle(target));

            if (id == 1)
            {
                if (manager.Align(target, Zone.Center))
                {
                    SetStatus("Centrada: «" + title + "»");
                    RefreshNow(true);
                    LoadGeometryFromSelected();
                }
            }
            else if (id == 2)
            {
                bool wasMini = manager.IsMini(target);
                if (manager.ToggleMini(target))
                {
                    if (wasMini)
                        SetStatus("Tamaño original restaurado: «" + title + "»");
                    else
                        SetStatus("Modo mini activado (" + settings.MiniWidth + "×" + settings.MiniHeight + "): «" + title + "»");
                    RefreshNow(true);
                    LoadGeometryFromSelected();
                }
            }
            else if (id >= 101 && id <= 109)
            {
                Zone zone = NumpadZone(id - 100);
                if (manager.Align(target, zone))
                {
                    SetStatus(ZoneDoneMessage(zone) + ": «" + title + "»");
                    RefreshNow(true);
                    LoadGeometryFromSelected();
                }
            }
        }

        // ------------------------------------------------------------------
        //  Mensajes de ventana, mostrar/ocultar y salida
        // ------------------------------------------------------------------

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                HandleHotkey(m.WParam.ToInt32());
                return;
            }
            if (m.Msg == Native.WM_SHOW_PANEL)
            {
                ShowPanel();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            // El panel queda por encima de las ventanas mini (que son "siempre visibles")
            // mientras está abierto; al ocultarse en la bandeja deja de ser topmost.
            TopMost = Visible;
        }

        public void ShowPanel()
        {
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            RefreshNow(true);
            if (lstWindows.SelectedIndex < 0 && lstWindows.Items.Count > 0)
                lstWindows.SelectedIndex = 0;
            else
                UpdateSelectionUi();
        }

        /// <summary>Avisa al usuario de que hay ventanas recuperadas del modo mini.</summary>
        public void OfferMiniRecovery()
        {
            int n = manager.RecoveredMiniCount;
            if (n <= 0) return;
            string plural = n == 1 ? " ventana" : " ventanas";
            if (Visible)
            {
                SetStatus("Modo mini recuperado en " + n + plural + ".");
            }
            else if (trayIcon != null)
            {
                try
                {
                    trayIcon.ShowBalloonTip(3000, "Centro de Ventanas",
                        "Hay " + n + plural + " que siguen en modo mini. Abre el panel para restaurarlas a su tamaño y posición originales.",
                        ToolTipIcon.Info);
                }
                catch
                {
                }
            }
        }

        public void ExitApp()
        {
            exiting = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && settings.CloseToTray && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (!balloonShown && trayIcon != null)
                {
                    balloonShown = true;
                    try
                    {
                        trayIcon.ShowBalloonTip(2500, "Centro de Ventanas",
                            "Sigue activo en la bandeja del sistema. Haz doble clic en su icono para abrir el panel; para salir, usa el menú del icono.",
                            ToolTipIcon.Info);
                    }
                    catch
                    {
                    }
                }
                return;
            }

            settings.Save();
            manager.FlushMiniStates();
            if (refreshTimer != null) refreshTimer.Stop();
            UnregisterHotkeys();
            if (trayIcon != null) trayIcon.Visible = false;
            base.OnFormClosing(e);
        }
    }
}
