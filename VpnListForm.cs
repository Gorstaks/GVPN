using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GVPN
{
    public class VpnListForm : Form
    {
        private static readonly Color Navy = ColorTranslator.FromHtml("#11162C");
        private static readonly Color Card = ColorTranslator.FromHtml("#1B2142");
        private static readonly Color Cyan = ColorTranslator.FromHtml("#2DD4F0");
        private readonly VpnManager manager;
        private readonly Logger logger;
        private readonly DataGridView grid = new BufferedGrid();
        private readonly Label status = new Label();
        private readonly CheckBox latency = new CheckBox();
        private readonly TextBox search = new TextBox();
        private readonly List<VpnServer> visibleServers = new List<VpnServer>();
        private List<VpnServer> servers = new List<VpnServer>();
        private readonly Button best, selected, refresh;
        private readonly Timer animation = new Timer { Interval = 32 };
        private int angle;
        private bool busy, connecting, refreshing;
        private readonly CheckBox motion = new CheckBox();
        private volatile bool cancelRequested;

        private class BufferedGrid : DataGridView
        {
            public BufferedGrid() { DoubleBuffered = true; }
        }

        public VpnListForm(VpnManager vpnManager, Logger logger)
        {
            manager = vpnManager;
            this.logger = logger;
            Text = "GVPN";
            Icon = new Icon(typeof(VpnListForm), "GVPN.ico");
            Font = new Font("Segoe UI", 10);
            BackColor = Navy;
            ForeColor = Color.White;
            DoubleBuffered = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(920, 600);
            MinimumSize = new Size(760, 450);
            Padding = new Padding(24, 150, 24, 84);

            Controls.Add(new Label { Text = "VPN servers", AutoSize = true, Location = new Point(93, 19),
                Font = new Font(Font.FontFamily, 18, FontStyle.Bold) });
            status.SetBounds(96, 59, 595, 28);
            status.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
            status.AutoEllipsis = true;
            status.ForeColor = Cyan;
            Controls.Add(status);
            motion.SetBounds(764, 31, 135, 32);
            motion.Text = "Animations";
            motion.Checked = true;
            motion.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            motion.CheckedChanged += (sender, args) => { animation.Enabled = motion.Checked; Invalidate(); };
            Controls.Add(motion);

            Controls.Add(new Label { Text = "Country or IP", AutoSize = true, Location = new Point(24, 109) });
            search.SetBounds(137, 106, 396, 30);
            search.Anchor = status.Anchor;
            search.BackColor = Card;
            search.ForeColor = Color.White;
            search.BorderStyle = BorderStyle.FixedSingle;
            search.AccessibleName = "Filter by country or IP";
            search.TextChanged += (s, e) => Populate();
            Controls.Add(search);
            latency.SetBounds(553, 104, 186, 30);
            latency.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            latency.Text = "Prefer lowest latency";
            latency.Checked = manager != null && manager.PreferLatency;
            latency.CheckedChanged += (sender, args) =>
            {
                if (manager != null) manager.PreferLatency = latency.Checked;
                servers = ServerRanking.Order(servers, latency.Checked);
                Populate();
            };
            Controls.Add(latency);
            refresh = MakeButton("Refresh", 744, 99, false);
            refresh.Click += (s, e) => LoadServers();
            best = MakeButton("Connect best", 744, 536, true);
            best.BackColor = Cyan;
            best.ForeColor = Navy;
            selected = MakeButton("Connect selected", 578, 536, true);
            selected.Click += (s, e) => Connect(false);
            best.Click += (s, e) => Connect(true);
            var close = MakeButton("Close", 24, 536, true);
            close.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            close.Click += (s, e) => Close();
            CancelButton = close;

            grid.Dock = DockStyle.Fill;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
            grid.MultiSelect = grid.RowHeadersVisible = grid.EnableHeadersVisualStyles = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.BackgroundColor = Card;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.GridColor = Navy;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ColumnHeadersHeight = 42;
            grid.RowTemplate.Height = 38;
            grid.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Card, ForeColor = Color.White,
                SelectionBackColor = Color.FromArgb(63, 76, 158), SelectionForeColor = Color.White, Padding = new Padding(8,0,0,0) };
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(37,44,84),
                ForeColor = Cyan, Padding = new Padding(8,0,0,0), SelectionBackColor = Color.FromArgb(37,44,84) };
            foreach (string title in new[] { "Country", "Server", "Transport", "Est. km", "Local ms", "Mbps", "Users" })
                grid.Columns.Add(title, title);
            grid.Columns[0].FillWeight = 155;
            grid.Columns[1].FillWeight = 145;
            grid.Columns[3].DefaultCellStyle.NullValue = "-";
            grid.Columns[4].DefaultCellStyle.NullValue = "-";
            grid.Columns[3].ToolTipText = "Estimated distance between your direct IP and the VPN endpoint (DB-IP City Lite)";
            grid.Columns[4].ToolTipText = "Direct TCP setup time or UDP server ping for nearby servers, when available";
            grid.Columns[5].DefaultCellStyle.Format = "N1";
            grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) Connect(false); };
            Controls.Add(grid);
            animation.Tick += (s, e) =>
            {
                angle = (angle + (busy || refreshing ? 6 : 2)) % 360;
                Invalidate(new Rectangle(20, 12, 72, 81));
                Invalidate(new Rectangle(ClientSize.Width - 374, 15, 210, 62));
            };
            animation.Start();
            Shown += (s, e) => LoadServers();
        }

        private sealed class ActionButton : Button
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                if (Enabled) { base.OnPaint(e); return; }
                e.Graphics.Clear(Color.FromArgb(34, 43, 80));
                TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Color.FromArgb(169, 181, 222),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        private Button MakeButton(string caption, int x, int y, bool bottom)
        {
            var button = new ActionButton { Text = caption, FlatStyle = FlatStyle.Flat, BackColor = Card,
                Cursor = Cursors.Hand, Anchor = AnchorStyles.Right | (bottom ? AnchorStyles.Bottom : AnchorStyles.Top) };
            button.SetBounds(x, y, 152, 40);
            button.FlatAppearance.BorderSize = 0;
            Controls.Add(button);
            return button;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var track = new Pen(Card, 4))
            using (var arc = new Pen(Cyan, 3))
            {
                // Moving points on three routes across the header.
                int x = ClientSize.Width - 366;
                if (x > 375)
                {
                    var path = new Point[] { new Point(x, 42), new Point(x+51, 24),
                        new Point(x+105, 50), new Point(x+181, 29) };
                    using (var line = new Pen(Color.FromArgb(69,83,151), 2)) g.DrawLines(line, path);
                    using (var glow = new SolidBrush(Cyan))
                    using (var halo = new SolidBrush(Color.FromArgb(42,Cyan)))
                    {
                        foreach (var node in path) g.FillEllipse(glow,node.X-3,node.Y-3,6,6);
                        for (int i = 0; i < 3; i++)
                        {
                            float t = ((angle + i*90) % 360) / 360f;
                            float px = path[i].X + (path[i+1].X-path[i].X)*t;
                            float py = path[i].Y + (path[i+1].Y-path[i].Y)*t;
                            g.FillEllipse(halo,px-8,py-8,16,16);
                            g.FillEllipse(glow,px-3,py-3,6,6);
                        }
                    }
                }
                g.DrawEllipse(track, 26, 26, 52, 52);
                g.DrawArc(arc, 26, 26, 52, 52, angle, busy || refreshing ? 110 : 252);
                using (var secondary = new Pen(Color.FromArgb(118,131,255), 3))
                    g.DrawArc(secondary, 32, 32, 40, 40, -angle, 88);
                g.DrawLines(arc, new[] { new Point(40,47), new Point(52,41), new Point(64,47),
                    new Point(61,59), new Point(52,66), new Point(43,59), new Point(40,47) });
            }
        }

        private void SetBusy(bool value)
        {
            busy = value;
            refresh.Text = refreshing ? "Refreshing..." : "Refresh";
            refresh.Enabled = !busy && !refreshing;
            latency.Enabled = search.Enabled = grid.Enabled = !busy;
            best.Enabled = selected.Enabled = !busy && visibleServers.Count > 0;
            Invalidate();
        }

        private async void LoadServers()
        {
            if (refreshing || manager == null) return;
            refreshing = true;
            SetBusy(servers.Count == 0);
            status.Text = "Finding nearby VPN Gate servers...";
            try
            {
                if (servers.Count == 0)
                {
                    var cached = await Task.Run(() => manager.CachedServers());
                    if (IsDisposed) return;
                    if (cached.Count > 0)
                    {
                        servers = cached;
                        Populate();
                        status.Text = cached.Count + " cached servers   /   Checking your location...";
                        var ranked = await Task.Run(() => manager.RankCachedServers());
                        if (IsDisposed) return;
                        if (ranked.Count > 0) servers = ranked;
                        grid.CurrentCell = null;
                        Populate();
                        SetBusy(false);
                        status.Text = servers.Count + " cached servers   /   Refreshing in background";
                    }
                }
                var result = await Task.Run(() => manager.GetAllVpnServers());
                if (IsDisposed || connecting) return;
                if (result.Count > 0) servers = result;
                Populate();
                if (manager.DirectoryError != null && servers.Count > 0)
                    status.Text = servers.Count + " cached servers   /   " + manager.DirectoryError;
            }
            catch (Exception ex) { if (!connecting) ReportError(ex); }
            finally
            {
                refreshing = false;
                if (!IsDisposed) SetBusy(connecting);
            }
        }

        private void Populate()
        {
            var previous = grid.CurrentRow == null ? null : grid.CurrentRow.Tag as VpnServer;
            visibleServers.Clear();
            grid.Rows.Clear();
            string query = search.Text.Trim();
            foreach (var server in servers)
            {
                if ((server.CountryLong + " " + server.Country + " " + server.IP)
                    .IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                visibleServers.Add(server);
                int row = grid.Rows.Add(server.CountryLong, server.IP, server.Protocol.ToUpperInvariant() + " / " + server.Port,
                    server.DistanceKm, server.LocalMs, server.Speed / 1000000.0, server.Sessions);
                grid.Rows[row].Tag = server;
                if (previous != null && previous.IP == server.IP && previous.Port == server.Port)
                    grid.CurrentCell = grid.Rows[row].Cells[0];
            }
            status.Text = servers.Count == 0 ? ((manager == null ? null : manager.DirectoryError) ?? "Directory unavailable. Try Refresh or check View Logs.") :
                visibleServers.Count + " of " + servers.Count + " servers   /   " + (manager == null ? "" : manager.LocationSource);
            SetBusy(busy);
        }

        private async void Connect(bool automatic)
        {
            if (busy || grid.CurrentRow == null) return;
            var choices = automatic ? new List<VpnServer>(visibleServers) :
                new List<VpnServer> { (VpnServer)grid.CurrentRow.Tag };
            cancelRequested = false;
            connecting = true;
            SetBusy(true);
            status.Text = "Preparing connection...";
            try
            {
                bool ok = await Task.Run(() => manager.ConnectVpnWithFailover(choices, 5, () => cancelRequested,
                    (server, attempt, total) => BeginInvoke((MethodInvoker)delegate {
                        status.Text = "Connecting to " + server.IP + "   /   Attempt " + attempt + " of " + total;
                    })));
                connecting = false;
                if (ok || cancelRequested) Close();
                else status.Text = "Connection failed. Try another location or check View Logs.";
            }
            catch (Exception ex) { ReportError(ex); }
            finally { connecting = false; if (!IsDisposed) SetBusy(false); }
        }

        private void ReportError(Exception ex)
        {
            logger.Log("Server browser: " + ex.Message);
            if (!IsDisposed) status.Text = "Request failed. See View Logs for details.";
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (connecting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                cancelRequested = true;
                status.Text = "Cancelling connection...";
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) animation.Dispose();
            base.Dispose(disposing);
        }
    }
}
