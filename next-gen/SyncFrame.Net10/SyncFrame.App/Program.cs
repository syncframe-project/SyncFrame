using System.Drawing;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using SyncFrame.Core;
using SyncFrame.Win32;

namespace SyncFrame.App;

/// <summary>
/// SyncFrame v0.3.0-alpha (.NET 10 LTS + C# 14 + Microsoft.Web.WebView2).
/// Phase 1 Permanent Host: couples zero-UI EventDrivenCoreEngine + Windows ProcessJobGuard
/// directly to the GPU-accelerated Lumina v2 WebView2 interface with true backdrop-filter glass.
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        using var jobGuard = new ProcessJobGuard();
        var engine = new EventDrivenCoreEngine("#38BDF8");

        var form = new Form
        {
            Text = "SyncFrame v0.3.0 — Lumina Next-Gen (.NET 10 + WebView2)",
            WindowState = FormWindowState.Maximized,
            FormBorderStyle = FormBorderStyle.None,
            BackColor = Color.FromArgb(6, 7, 10)
        };

        var web = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Color.FromArgb(6, 7, 10)
        };
        form.Controls.Add(web);

        form.Load += async (_, _) =>
        {
            await web.EnsureCoreWebView2Async();
            web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            web.CoreWebView2.Settings.AreDevToolsEnabled = true;

            engine.StateJsonPublished += json =>
            {
                if (!form.IsDisposed && web.CoreWebView2 != null)
                {
                    form.BeginInvoke(() =>
                    {
                        try { web.CoreWebView2.PostWebMessageAsJson(json); } catch { }
                    });
                }
            };

            web.CoreWebView2.WebMessageReceived += (_, e) =>
            {
                string cmdJson = e.TryGetWebMessageAsString();
                string reply = engine.ExecuteFrontendCommandJson(cmdJson);
                if (!string.IsNullOrEmpty(reply))
                {
                    web.CoreWebView2.PostWebMessageAsJson(reply);
                }
            };

            string uiPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "ui", "index.html"));
            if (!File.Exists(uiPath))
            {
                uiPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "lumina-webview", "ui", "index.html"));
            }
            if (File.Exists(uiPath))
            {
                web.Source = new Uri(uiPath);
            }
        };

        form.KeyPreview = true;
        form.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape && e.Shift) form.Close();
        };

        Application.Run(form);
    }
}
