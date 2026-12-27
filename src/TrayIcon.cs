using System;
using System.Drawing;
using System.Windows;
using Forms = System.Windows.Forms;

namespace Makra
{
    /// <summary>Ikona u hodin s nabidkou.</summary>
    public sealed class TrayIcon : IDisposable
    {
        private readonly Forms.NotifyIcon _icon;
        private readonly Forms.MenuItem _record, _play, _hotkeys;

        public event Action OpenRequested;
        public event Action RecordRequested;
        public event Action PlayRequested;
        public event Action HotkeysToggled;
        public event Action ExitRequested;
        /// <summary>Pred otevrenim nabidky – cas doplnit aktualni stav.</summary>
        public event Action MenuOpening;

        public TrayIcon()
        {
            _record = new Forms.MenuItem("Nahrát", (s, e) => Raise(RecordRequested));
            _play = new Forms.MenuItem("Přehrát", (s, e) => Raise(PlayRequested));
            _hotkeys = new Forms.MenuItem("Zkratky zapnuté", (s, e) => Raise(HotkeysToggled));
            var open = new Forms.MenuItem("Otevřít Makra", (s, e) => Raise(OpenRequested)) { DefaultItem = true };
            var exit = new Forms.MenuItem("Ukončit", (s, e) => Raise(ExitRequested));
            var menu = new Forms.ContextMenu(new[]
            {
                open, new Forms.MenuItem("-"), _record, _play, _hotkeys, new Forms.MenuItem("-"), exit
            });
            menu.Popup += (s, e) => Raise(MenuOpening);

            _icon = new Forms.NotifyIcon { Text = "Makra", ContextMenu = menu };
            using (var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Makra;component/Makra.ico")).Stream)
                _icon.Icon = new Icon(stream, Forms.SystemInformation.SmallIconSize);
            _icon.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) Raise(OpenRequested); };
            _icon.BalloonTipClicked += (s, e) => Raise(OpenRequested);
            _icon.Visible = true;
        }

        public void SetMenu(string record, bool canRecord, string play, bool canPlay, bool hotkeysOn)
        {
            _record.Text = record;
            _record.Enabled = canRecord;
            _play.Text = play;
            _play.Enabled = canPlay;
            _hotkeys.Checked = hotkeysOn;
        }

        public void Notify(string title, string text)
        {
            _icon.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.None);
        }

        private static void Raise(Action a) { if (a != null) a(); }

        public void Dispose()
        {
            _icon.Visible = false;
            if (_icon.Icon != null) _icon.Icon.Dispose();
            _icon.Dispose();
        }
    }
}
