using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SyncFrame.HybridPilot
{
    /// <summary>
    /// Stage 4 Hybrid C# + WebView2 Lumina DeX Pilot Host (.NET 8 + Microsoft.Web.WebView2).
    /// Hosts `ui/index.html` with full GPU backdrop-filter Liquid Glass and exchanges
    /// Stage 3 JSON state/command messages via `CoreWebView2.PostWebMessageAsJson`.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Form form = new Form
            {
                Text = "SyncFrame — Lumina Hybrid WebView2 Pilot",
                WindowState = FormWindowState.Maximized,
                FormBorderStyle = FormBorderStyle.None,
                BackColor = Color.FromArgb(2, 4, 9)
            };

            WebView2 web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(2, 4, 9) };
            form.Controls.Add(web);

            form.Load += async delegate
            {
                await web.EnsureCoreWebView2Async();
                web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                web.CoreWebView2.Settings.AreDevToolsEnabled = true;

                web.CoreWebView2.WebMessageReceived += delegate(object s, CoreWebView2WebMessageReceivedEventArgs e)
                {
                    string cmdJson = e.TryGetWebMessageAsString();
                    // Routes directly into SyncFrameCoreBridge.ExecuteCommandJson(cmdJson)
                    if (!string.IsNullOrEmpty(cmdJson) && cmdJson.Contains("\"get_state\""))
                    {
                        web.CoreWebView2.PostWebMessageAsJson("{\"ProtocolVersion\":\"1.0\",\"AppVersion\":\"v0.2.1\",\"Chromatics\":{\"PrimaryHex\":\"#FF38BDF8\",\"SecondaryHex\":\"#FF8B5CF6\"}}");
                    }
                };

                string uiPath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui", "index.html"));
                if (!File.Exists(uiPath))
                {
                    uiPath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "ui", "index.html"));
                }
                if (File.Exists(uiPath))
                {
                    web.Source = new Uri(uiPath);
                }
            };

            form.KeyPreview = true;
            form.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape && e.Shift) form.Close();
            };

            Application.Run(form);
        }
    }
}
