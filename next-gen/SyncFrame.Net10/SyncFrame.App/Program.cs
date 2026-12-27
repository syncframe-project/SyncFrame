using System.Drawing;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;
using SyncFrame.Core;
using SyncFrame.Win32;

namespace SyncFrame.App;

/// <summary>
/// SyncFrame v0.5.0-p1 (.NET 10 LTS + C# 14 + Microsoft.Web.WebView2).
/// Phase 1 Permanent Host: couples full .NET 10 `EventDrivenCoreEngine`, `CompanionBridgeServer` (port 27189),
/// `ProcessJobGuard`, and `Win32InputAndSystem` directly to the GPU-accelerated Lumina WebView2 UI.
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        using var jobGuard = new ProcessJobGuard();
        using var bridgeServer = new CompanionBridgeServer(27189);
        var engine = new EventDrivenCoreEngine("#38BDF8");
        engine.AttachBridgeServer(bridgeServer);
        engine.LockPcRequested += () => Win32InputAndSystem.LockPc();
        bridgeServer.MagicInputReceived += pkt =>
        {
            switch (pkt.Kind)
            {
                case "move":
                    Win32InputAndSystem.MoveMouseRelative(pkt.Dx, pkt.Dy, engine.ConfigSync.Current.MagicSensitivity);
                    break;
                case "abs_xy":
                    Win32InputAndSystem.MoveMouseAbsoluteNormalized(pkt.NormX, pkt.NormY);
                    break;
                case "click":
                    Win32InputAndSystem.ClickMouse(string.Equals(pkt.Button, "right", StringComparison.OrdinalIgnoreCase));
                    break;
                case "scroll":
                    Win32InputAndSystem.ScrollMouse(pkt.ScrollY);
                    break;
                case "text":
                    Win32InputAndSystem.InjectUnicodeText(pkt.Text);
                    break;
            }
        };
        try { bridgeServer.Start(); } catch { }

        var form = new Form
        {
            Text = "SyncFrame v0.5.0-p1 — Lumina Next-Gen (.NET 10 LTS + WebView2)",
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
                if (!form.IsDisposed && web.CoreWebView2 is not null)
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
