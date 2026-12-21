using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace CentroDeVentanas
{
    public partial class MainForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(37, 99, 235);
        private static readonly Color AccentHover = Color.FromArgb(29, 78, 216);
        private static readonly Color AccentDown = Color.FromArgb(23, 64, 180);
        private static readonly Color TextDark = Color.FromArgb(24, 32, 48);
        private static readonly Color TextMuted = Color.FromArgb(100, 110, 125);
        private static readonly Color BorderGray = Color.FromArgb(203, 213, 225);
        private static readonly Color PageBg = Color.FromArgb(244, 246, 250);
        private static readonly Color WarnColor = Color.FromArgb(161, 98, 7);
        private static readonly Color OkColor = Color.FromArgb(21, 128, 61);

        private readonly AppSettings settings;
        private readonly WindowManager manager;
        private readonly uint ownPid;

        // Pestaña "Control de ventanas"
        private ListBox lstWindows;
        private Label lblEmpty;
        private Button btnFront;
        private Button btnTopMost;
        private Button btnRefresh;
        private Button btnMini;
        private Button btnHalfLeft;
        private Button btnHalfRight;
        private Button btnRead;
        private Button btnApplyExact;
        private NumericUpDown numMiniW;
        private NumericUpDown numMiniH;
        private CheckBox chkMiniCenter;
        private CheckBox chkMiniTopMost;
        private NumericUpDown numX;
        private NumericUpDown numY;
        private NumericUpDown numW;
        private NumericUpDown numH;
        private Label lblHotkeyInfo;
        private readonly List<Button> actionButtons = new List<Button>();

        // Pestaña "Ajustes"
        private HotkeyBox hkCenter;
        private HotkeyBox hkMini;
        private CheckBox chkNumPad;
        private Label lblHotkeyStatus;
        private NumericUpDown numMargin;
        private CheckBox chkAutoCenter;
        private CheckBox chkAutoMini;
        private CheckBox chkStartup;
        private CheckBox chkCloseToTray;
        private CheckBox chkStartMin;
        private Button btnApplyHotkeys;

        // Estado
        private ToolStripStatusLabel lblStatus;
        private NotifyIcon trayIcon;
        private ContextMenuStrip trayMenu;
        private ToolTip toolTip;
        private Font fontTitle;
        private Font fontDetail;
        private Font fontSmall;
        private Font fontSymbol;
        private Font fontButtonBold;
        private Icon appIcon;

        public MainForm(AppSettings settings)
        {
            this.settings = settings;
            this.manager = new WindowManager(settings);
            this.ownPid = (uint)Process.GetCurrentProcess().Id;

            InitializeUi();
            LoadSettingsIntoUi();
            SetupTrayAndTimer();

            // Fuerza la creación del handle (necesario para atajos globales aunque arranque oculto).
            IntPtr forceHandle = Handle;
            RegisterHotkeys();
            RefreshNow(true);
            if (manager.RecoveredMiniCount > 0)
            {
                int n = manager.RecoveredMiniCount;
                SetStatus("Modo mini recuperado en " + n + (n == 1 ? " ventana." : " ventanas."));
            }
        }

        // ------------------------------------------------------------------
        //  Construcción de la interfaz
        // ------------------------------------------------------------------

        private void InitializeUi()
        {
            Text = "Centro de Ventanas";
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleMode = AutoScaleMode.Font;
            AutoScaleDimensions = new SizeF(7F, 15F);
            ClientSize = new Size(980, 668);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = PageBg;
            KeyPreview = false;

            appIcon = LoadAppIcon();
            Icon = appIcon;

            fontTitle = new Font("Segoe UI", 9.75F, FontStyle.Bold, GraphicsUnit.Point);
            fontDetail = new Font("Segoe UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point);
            fontSmall = new Font("Segoe UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point);
            fontSymbol = new Font("Segoe UI Symbol", 12.5F, FontStyle.Regular, GraphicsUnit.Point);
            fontButtonBold = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point);

            toolTip = new ToolTip();
            toolTip.AutoPopDelay = 8000;
            toolTip.InitialDelay = 350;
            toolTip.ReshowDelay = 100;

            TabControl tabs = new TabControl();
            tabs.Location = new Point(8, 8);
            tabs.Size = new Size(964, 634);

            TabPage tabMain = new TabPage("Control de ventanas");
            tabMain.BackColor = PageBg;
            TabPage tabSettings = new TabPage("Ajustes");
            tabSettings.BackColor = PageBg;
            tabs.TabPages.Add(tabMain);
            tabs.TabPages.Add(tabSettings);
            Controls.Add(tabs);

            BuildTabMain(tabMain);
            BuildTabSettings(tabSettings);

            StatusStrip strip = new StatusStrip();
            strip.SizingGrip = false;
            strip.BackColor = Color.White;
            lblStatus = new ToolStripStatusLabel();
            lblStatus.Spring = true;
            lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblStatus.ForeColor = TextMuted;
            lblStatus.Text = "Listo";
            strip.Items.Add(lblStatus);
            Controls.Add(strip);
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                Icon ico = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (ico != null) return ico;
            }
            catch
            {
            }
            return SystemIcons.Application;
        }

        private void BuildTabMain(TabPage page)
        {
            // ----- Lista de ventanas -----
            lstWindows = new ListBox();
            lstWindows.Location = new Point(14, 12);
            lstWindows.Size = new Size(468, 506);
            lstWindows.DrawMode = DrawMode.OwnerDrawFixed;
            lstWindows.ItemHeight = 46;
            lstWindows.IntegralHeight = false;
            lstWindows.BorderStyle = BorderStyle.FixedSingle;
            lstWindows.BackColor = Color.White;
            lstWindows.SelectionMode = SelectionMode.One;
            lstWindows.DrawItem += lstWindows_DrawItem;
            lstWindows.SelectedIndexChanged += lstWindows_SelectedIndexChanged;
            page.Controls.Add(lstWindows);

            lblEmpty = new Label();
            lblEmpty.Location = new Point(15, 13);
            lblEmpty.Size = new Size(466, 504);
            lblEmpty.BackColor = Color.White;
            lblEmpty.ForeColor = TextMuted;
            lblEmpty.TextAlign = ContentAlignment.MiddleCenter;
            lblEmpty.Text = "No hay ventanas disponibles.\r\nAbre una aplicación y pulsa «Refrescar».";
            lblEmpty.Visible = false;
            page.Controls.Add(lblEmpty);
            lblEmpty.BringToFront();

            btnFront = MakeButton("Traer al frente", false, 14, 528, 124, 32);
            btnFront.Click += delegate { BringSelectedToFront(); };
            page.Controls.Add(btnFront);

            btnTopMost = MakeButton("Siempre visible", false, 146, 528, 140, 32);
            btnTopMost.Click += delegate { ToggleTopMostSelected(); };
            page.Controls.Add(btnTopMost);

            btnRefresh = MakeButton("Refrescar", false, 294, 528, 92, 32);
            btnRefresh.Click += delegate { RefreshNow(true); SetStatus("Lista actualizada."); };
            page.Controls.Add(btnRefresh);

            Label lblListHint = MakeLabel("Selecciona una ventana para alinearla, centrarla o aplicarle el modo mini.",
                14, 568, 468, 22, TextMuted, fontSmall);
            page.Controls.Add(lblListHint);

            actionButtons.Add(btnFront);
            actionButtons.Add(btnTopMost);

            // ----- Grupo: Alinear y centrar -----
            GroupBox grpAlign = MakeGroup("Alinear y centrar", 496, 12, 448, 194);
            page.Controls.Add(grpAlign);

            string[] glyphs = { "↖", "↑", "↗", "←", "Centro", "→", "↙", "↓", "↘" };
            Zone[] zones =
            {
                Zone.TopLeft, Zone.TopCenter, Zone.TopRight,
                Zone.MiddleLeft, Zone.Center, Zone.MiddleRight,
                Zone.BottomLeft, Zone.BottomCenter, Zone.BottomRight
            };
            string[] tips =
            {
                "Arriba a la izquierda (con margen)",
                "Arriba, centrada horizontalmente",
                "Arriba a la derecha (con margen)",
                "Izquierda, centrada verticalmente",
                "Centrar en la pantalla sin cambiar el tamaño",
                "Derecha, centrada verticalmente",
                "Abajo a la izquierda (con margen)",
                "Abajo, centrada horizontalmente",
                "Abajo a la derecha (con margen)"
            };

            for (int i = 0; i < 9; i++)
            {
                int col = i % 3;
                int row = i / 3;
                bool isCenter = zones[i] == Zone.Center;
                Button b = MakeButton(glyphs[i], isCenter, 16 + col * 102, 26 + row * 44, 94, 40);
                if (!isCenter) b.Font = fontSymbol;
                else b.Font = fontButtonBold;
                toolTip.SetToolTip(b, tips[i]);
                Zone zone = zones[i];
                b.Click += delegate { AlignSelected(zone); };
                grpAlign.Controls.Add(b);
                actionButtons.Add(b);
            }

            btnHalfLeft = MakeButton("Mitad izq.", false, 326, 26, 108, 38);
            toolTip.SetToolTip(btnHalfLeft, "Ocupar la mitad izquierda de la pantalla");
            btnHalfLeft.Click += delegate { SnapHalfSelected(true); };
            grpAlign.Controls.Add(btnHalfLeft);
            actionButtons.Add(btnHalfLeft);

            btnHalfRight = MakeButton("Mitad der.", false, 326, 70, 108, 38);
            toolTip.SetToolTip(btnHalfRight, "Ocupar la mitad derecha de la pantalla");
            btnHalfRight.Click += delegate { SnapHalfSelected(false); };
            grpAlign.Controls.Add(btnHalfRight);
            actionButtons.Add(btnHalfRight);

            Label lblHalfHint = MakeLabel("Ajusta la ventana al 50 % del ancho de su pantalla.",
                326, 114, 108, 42, TextMuted, fontSmall);
            grpAlign.Controls.Add(lblHalfHint);

            Label lblAlignHint = MakeLabel("Alinea la ventana seleccionada dentro de su pantalla sin cambiar su tamaño.",
                16, 164, 416, 20, TextMuted, fontSmall);
            grpAlign.Controls.Add(lblAlignHint);

            // ----- Grupo: Modo mini -----
            GroupBox grpMini = MakeGroup("Modo mini (sin minimizar)", 496, 214, 448, 142);
            page.Controls.Add(grpMini);

            Label lblMiniSize = MakeLabel("Tamaño mini:", 16, 27, 84, 20, TextDark, Font);
            grpMini.Controls.Add(lblMiniSize);

            numMiniW = MakeNumeric(102, 24, 64, 100, 4000, 480, 10);
            numMiniW.ValueChanged += delegate { MiniSizeChanged(); };
            grpMini.Controls.Add(numMiniW);

            Label lblTimes = MakeLabel("×", 170, 27, 16, 20, TextMuted, Font);
            lblTimes.TextAlign = ContentAlignment.MiddleCenter;
            grpMini.Controls.Add(lblTimes);

            numMiniH = MakeNumeric(188, 24, 64, 100, 4000, 320, 10);
            numMiniH.ValueChanged += delegate { MiniSizeChanged(); };
            grpMini.Controls.Add(numMiniH);

            chkMiniCenter = new CheckBox();
            chkMiniCenter.Text = "Centrar al activar";
            chkMiniCenter.Location = new Point(266, 26);
            chkMiniCenter.Size = new Size(170, 22);
            chkMiniCenter.CheckedChanged += delegate { MiniCenterChanged(); };
            grpMini.Controls.Add(chkMiniCenter);

            chkMiniTopMost = new CheckBox();
            chkMiniTopMost.Text = "Mantener siempre visible mientras esté en modo mini";
            chkMiniTopMost.Location = new Point(16, 58);
            chkMiniTopMost.Size = new Size(420, 22);
            chkMiniTopMost.CheckedChanged += delegate { MiniTopMostChanged(); };
            grpMini.Controls.Add(chkMiniTopMost);

            btnMini = MakeButton("Activar modo mini", true, 16, 92, 214, 34);
            btnMini.Font = fontButtonBold;
            btnMini.Click += delegate { ToggleMiniSelected(); };
            grpMini.Controls.Add(btnMini);
            actionButtons.Add(btnMini);

            Label lblMiniHint = MakeLabel("La ventana no se minimiza: solo se encoge y se puede mover o alinear como cualquier otra.",
                240, 91, 196, 40, TextMuted, fontSmall);
            grpMini.Controls.Add(lblMiniHint);

            // ----- Grupo: Posición y tamaño exactos -----
            GroupBox grpExact = MakeGroup("Posición y tamaño exactos", 496, 362, 448, 146);
            page.Controls.Add(grpExact);

            Label lblExactHelp = MakeLabel("Coordenadas relativas al área de trabajo de la pantalla de la ventana.",
                16, 22, 420, 18, TextMuted, fontSmall);
            grpExact.Controls.Add(lblExactHelp);

            grpExact.Controls.Add(MakeLabel("X", 16, 51, 16, 20, TextDark, Font));
            numX = MakeNumeric(34, 48, 62, -10000, 10000, 0, 10);
            grpExact.Controls.Add(numX);

            grpExact.Controls.Add(MakeLabel("Y", 104, 51, 16, 20, TextDark, Font));
            numY = MakeNumeric(122, 48, 62, -10000, 10000, 0, 10);
            grpExact.Controls.Add(numY);

            grpExact.Controls.Add(MakeLabel("Ancho", 192, 51, 44, 20, TextDark, Font));
            numW = MakeNumeric(238, 48, 66, 50, 10000, 800, 10);
            grpExact.Controls.Add(numW);

            grpExact.Controls.Add(MakeLabel("Alto", 312, 51, 30, 20, TextDark, Font));
            numH = MakeNumeric(344, 48, 66, 50, 10000, 600, 10);
            grpExact.Controls.Add(numH);

            btnRead = MakeButton("Leer ventana", false, 16, 90, 118, 32);
            btnRead.Click += delegate { ReadSelectedGeometry(); };
            grpExact.Controls.Add(btnRead);
            actionButtons.Add(btnRead);

            btnApplyExact = MakeButton("Aplicar", false, 142, 90, 104, 32);
            btnApplyExact.Click += delegate { ApplyExactSelected(); };
            grpExact.Controls.Add(btnApplyExact);
            actionButtons.Add(btnApplyExact);

            Label lblExactHint = MakeLabel("Si cambias el tamaño, la ventana sale del modo mini.",
                256, 86, 180, 40, TextMuted, fontSmall);
            grpExact.Controls.Add(lblExactHint);

            lblHotkeyInfo = MakeLabel("", 496, 520, 448, 54, TextMuted, fontSmall);
            page.Controls.Add(lblHotkeyInfo);
        }

        private void BuildTabSettings(TabPage page)
        {
            // ----- Atajos globales -----
            GroupBox grpKeys = MakeGroup("Atajos globales", 14, 12, 924, 196);
            page.Controls.Add(grpKeys);

            Label lblCenter = MakeLabel("Centrar ventana activa:", 16, 30, 158, 22, TextDark, Font);
            lblCenter.TextAlign = ContentAlignment.MiddleRight;
            grpKeys.Controls.Add(lblCenter);

            hkCenter = new HotkeyBox();
            hkCenter.Location = new Point(184, 27);
            hkCenter.Size = new Size(170, 24);
            hkCenter.HotkeyChanged += delegate { HotkeyBoxChanged(); };
            grpKeys.Controls.Add(hkCenter);

            grpKeys.Controls.Add(MakeLabel("Atajo global: funciona aunque este panel no esté activo.",
                370, 30, 520, 20, TextMuted, fontSmall));

            Label lblMini = MakeLabel("Alternar modo mini:", 16, 66, 158, 22, TextDark, Font);
            lblMini.TextAlign = ContentAlignment.MiddleRight;
            grpKeys.Controls.Add(lblMini);

            hkMini = new HotkeyBox();
            hkMini.Location = new Point(184, 63);
            hkMini.Size = new Size(170, 24);
            hkMini.HotkeyChanged += delegate { HotkeyBoxChanged(); };
            grpKeys.Controls.Add(hkMini);

            grpKeys.Controls.Add(MakeLabel("Púlsalo otra vez para restaurar el tamaño y la posición originales.",
                370, 66, 520, 20, TextMuted, fontSmall));

            chkNumPad = new CheckBox();
            chkNumPad.Text = "Usar Ctrl+Alt+1…9 (teclado numérico) para alinear la ventana activa en las 9 zonas";
            chkNumPad.Location = new Point(16, 100);
            chkNumPad.Size = new Size(800, 22);
            chkNumPad.CheckedChanged += delegate { NumpadChanged(); };
            grpKeys.Controls.Add(chkNumPad);

            grpKeys.Controls.Add(MakeLabel("Los atajos actúan sobre la ventana activa. Si este panel está en primer plano, actúan sobre la ventana seleccionada en la lista.\r\nPara grabar un atajo, haz clic en su recuadro y pulsa la combinación (Ctrl, Alt o Shift + tecla). Supr o Retroceso lo borra.",
                16, 126, 894, 34, TextMuted, fontSmall));

            btnApplyHotkeys = MakeButton("Aplicar atajos", true, 16, 160, 126, 30);
            btnApplyHotkeys.Click += delegate { ApplyHotkeys(); };
            grpKeys.Controls.Add(btnApplyHotkeys);

            Button btnResetKeys = MakeButton("Restaurar predeterminados", false, 150, 160, 176, 30);
            btnResetKeys.Click += delegate { ResetHotkeys(); };
            grpKeys.Controls.Add(btnResetKeys);

            lblHotkeyStatus = MakeLabel("", 338, 160, 572, 30, TextMuted, fontSmall);
            grpKeys.Controls.Add(lblHotkeyStatus);

            // ----- Alineación y comportamiento -----
            GroupBox grpAuto = MakeGroup("Alineación y comportamiento", 14, 216, 456, 198);
            page.Controls.Add(grpAuto);

            grpAuto.Controls.Add(MakeLabel("Margen de alineación:", 16, 30, 140, 20, TextDark, Font));
            numMargin = MakeNumeric(160, 27, 64, 0, 500, 24, 4);
            numMargin.ValueChanged += delegate { AlignMarginChanged(); };
            grpAuto.Controls.Add(numMargin);
            grpAuto.Controls.Add(MakeLabel("px", 228, 30, 20, 20, TextMuted, Font));
            grpAuto.Controls.Add(MakeLabel("Separación con los bordes de la pantalla", 256, 30, 190, 20, TextMuted, fontSmall));

            chkAutoCenter = new CheckBox();
            chkAutoCenter.Text = "Centrar automáticamente las ventanas nuevas";
            chkAutoCenter.Location = new Point(16, 64);
            chkAutoCenter.Size = new Size(424, 22);
            chkAutoCenter.CheckedChanged += delegate { AutoBehaviorChanged(); };
            grpAuto.Controls.Add(chkAutoCenter);

            chkAutoMini = new CheckBox();
            chkAutoMini.Text = "Abrir las ventanas nuevas en modo mini";
            chkAutoMini.Location = new Point(16, 92);
            chkAutoMini.Size = new Size(424, 22);
            chkAutoMini.CheckedChanged += delegate { AutoBehaviorChanged(); };
            grpAuto.Controls.Add(chkAutoMini);

            grpAuto.Controls.Add(MakeLabel("Solo afecta a ventanas que aparezcan a partir de ese momento. Si el modo mini está activo, tiene prioridad sobre «centrar». Puede afectar a ventanas emergentes; desactívalo si algo se comporta de forma extraña.",
                16, 124, 424, 60, TextMuted, fontSmall));

            // ----- Sistema -----
            GroupBox grpSystem = MakeGroup("Sistema", 482, 216, 456, 198);
            page.Controls.Add(grpSystem);

            chkStartup = new CheckBox();
            chkStartup.Text = "Iniciar automáticamente con Windows";
            chkStartup.Location = new Point(16, 30);
            chkStartup.Size = new Size(424, 22);
            chkStartup.CheckedChanged += delegate { StartupChanged(); };
            grpSystem.Controls.Add(chkStartup);

            chkCloseToTray = new CheckBox();
            chkCloseToTray.Text = "Al cerrar el panel, ocultarlo en la bandeja del sistema";
            chkCloseToTray.Location = new Point(16, 60);
            chkCloseToTray.Size = new Size(424, 22);
            chkCloseToTray.CheckedChanged += delegate { CloseToTrayChanged(); };
            grpSystem.Controls.Add(chkCloseToTray);

            chkStartMin = new CheckBox();
            chkStartMin.Text = "Iniciar minimizado en la bandeja (al arrancar con Windows)";
            chkStartMin.Location = new Point(16, 90);
            chkStartMin.Size = new Size(424, 22);
            chkStartMin.CheckedChanged += delegate { StartMinimizedChanged(); };
            grpSystem.Controls.Add(chkStartMin);

            Button btnExit = MakeButton("Salir de la aplicación", false, 16, 130, 164, 32);
            btnExit.Click += delegate { ExitApp(); };
            grpSystem.Controls.Add(btnExit);

            grpSystem.Controls.Add(MakeLabel("También puedes salir desde el icono de la bandeja del sistema.",
                192, 128, 250, 36, TextMuted, fontSmall));

            // ----- Ayuda rápida -----
            GroupBox grpHelp = MakeGroup("Ayuda rápida", 14, 424, 924, 142);
            page.Controls.Add(grpHelp);

            Label lblHelp = new Label();
            lblHelp.Location = new Point(18, 26);
            lblHelp.Size = new Size(892, 104);
            lblHelp.ForeColor = TextMuted;
            lblHelp.Font = fontSmall;
            lblHelp.Text =
                "• Selecciona una ventana y pulsa una zona de la cuadrícula para colocarla ahí; «Centro» la centra en su pantalla sin cambiar su tamaño.\r\n" +
                "• Modo mini: encoge la ventana sin minimizarla y recuerda su tamaño y posición originales. Vuelve a pulsar el botón para restaurarlos.\r\n" +
                "• Mitad izq./der.: ocupa el 50 % del ancho de la pantalla. Posición exacta: X e Y son relativas al área de trabajo (sin la barra de tareas).\r\n" +
                "• La cuadrícula respeta el margen de alineación. Todo se guarda automáticamente en %APPDATA%\\CentroDeVentanas\\settings.ini.";
            grpHelp.Controls.Add(lblHelp);
        }

        private Button MakeButton(string text, bool primary, int x, int y, int w, int h)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.FlatStyle = FlatStyle.Flat;
            b.UseVisualStyleBackColor = false;
            b.Cursor = Cursors.Hand;
            b.TabStop = true;
            if (primary)
            {
                b.BackColor = Accent;
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.BorderColor = Accent;
                b.FlatAppearance.MouseOverBackColor = AccentHover;
                b.FlatAppearance.MouseDownBackColor = AccentDown;
            }
            else
            {
                b.BackColor = Color.White;
                b.ForeColor = Color.FromArgb(31, 41, 55);
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.BorderColor = BorderGray;
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(238, 243, 255);
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(219, 231, 254);
            }
            return b;
        }

        private static GroupBox MakeGroup(string text, int x, int y, int w, int h)
        {
            GroupBox g = new GroupBox();
            g.Text = text;
            g.Location = new Point(x, y);
            g.Size = new Size(w, h);
            g.ForeColor = TextDark;
            return g;
        }

        private static Label MakeLabel(string text, int x, int y, int w, int h, Color color, Font font)
        {
            Label l = new Label();
            l.Text = text;
            l.Location = new Point(x, y);
            l.Size = new Size(w, h);
            l.ForeColor = color;
            if (font != null) l.Font = font;
            l.BackColor = Color.Transparent;
            l.AutoSize = false;
            return l;
        }

        private static NumericUpDown MakeNumeric(int x, int y, int w, int min, int max, int value, int increment)
        {
            NumericUpDown n = new NumericUpDown();
            n.Location = new Point(x, y);
            n.Size = new Size(w, 24);
            n.Minimum = min;
            n.Maximum = max;
            n.Increment = increment;
            n.Value = value;
            n.TextAlign = HorizontalAlignment.Center;
            return n;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (refreshTimer != null) refreshTimer.Dispose();
                if (trayIcon != null) trayIcon.Dispose();
                if (trayMenu != null) trayMenu.Dispose();
                if (toolTip != null) toolTip.Dispose();
                if (fontTitle != null) fontTitle.Dispose();
                if (fontDetail != null) fontDetail.Dispose();
                if (fontSmall != null) fontSmall.Dispose();
                if (fontSymbol != null) fontSymbol.Dispose();
                if (fontButtonBold != null) fontButtonBold.Dispose();
                if (appIcon != null) appIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
