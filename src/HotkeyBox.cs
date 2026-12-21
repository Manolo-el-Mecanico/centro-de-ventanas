using System;
using System.Drawing;
using System.Windows.Forms;

namespace CentroDeVentanas
{
    /// <summary>Cuadro de texto que captura una combinación de teclas (Ctrl/Alt/Shift + tecla).</summary>
    public class HotkeyBox : TextBox
    {
        private Hotkey value = new Hotkey();
        private readonly Timer invalidTimer = new Timer();

        public event EventHandler HotkeyChanged;

        public HotkeyBox()
        {
            ReadOnly = true;
            TextAlign = HorizontalAlignment.Center;
            ShortcutsEnabled = false;
            Cursor = Cursors.Hand;
            BackColor = Color.White;
            invalidTimer.Interval = 350;
            invalidTimer.Tick += delegate
            {
                invalidTimer.Stop();
                BackColor = Color.White;
            };
        }

        public Hotkey Hotkey
        {
            get { return value; }
            set
            {
                this.value = value;
                Text = value.ToString();
            }
        }

        private static bool IsModifierKey(Keys k)
        {
            return k == Keys.ControlKey || k == Keys.LControlKey || k == Keys.RControlKey
                || k == Keys.Menu || k == Keys.LMenu || k == Keys.RMenu
                || k == Keys.ShiftKey || k == Keys.LShiftKey || k == Keys.RShiftKey
                || k == Keys.LWin || k == Keys.RWin
                || k == Keys.None || k == Keys.Control || k == Keys.Alt || k == Keys.Shift;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;

            Keys k = e.KeyCode;
            if (k == Keys.Back || k == Keys.Delete)
            {
                SetHotkey(new Hotkey(HotMods.None, Keys.None));
                return;
            }
            if (IsModifierKey(k)) return;

            HotMods mods = HotMods.None;
            if ((e.Modifiers & Keys.Control) == Keys.Control) mods |= HotMods.Ctrl;
            if ((e.Modifiers & Keys.Alt) == Keys.Alt) mods |= HotMods.Alt;
            if ((e.Modifiers & Keys.Shift) == Keys.Shift) mods |= HotMods.Shift;

            if (mods == HotMods.None)
            {
                // Un atajo global necesita al menos Ctrl, Alt o Shift.
                FlashInvalid();
                return;
            }
            SetHotkey(new Hotkey(mods, k));
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            e.Handled = true;
        }

        private void SetHotkey(Hotkey hk)
        {
            value = hk;
            Text = hk.ToString();
            if (HotkeyChanged != null) HotkeyChanged(this, EventArgs.Empty);
        }

        public void FlashInvalid()
        {
            BackColor = Color.FromArgb(255, 226, 224);
            invalidTimer.Stop();
            invalidTimer.Start();
        }
    }
}
