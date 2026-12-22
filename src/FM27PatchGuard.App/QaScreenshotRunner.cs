using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FM27PatchGuard.App.ViewModels;
using FM27PatchGuard.App.Views;

namespace FM27PatchGuard.App;

internal static class QaScreenshotRunner
{
    public static string? TryGetOutputDir(string[]? args)
    {
        if (args is null || args.Length == 0)
            return null;

        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--qa-capture", StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }

        return null;
    }

    public static async Task RunAsync(
        IClassicDesktopStyleApplicationLifetime desktop,
        MainWindow window,
        MainWindowViewModel vm,
        string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        var errors = new List<string>();
        var captured = new List<string>();
        var comboChecks = new List<object>();
        var scrollChecks = new List<object>();
        var overlapFindings = new List<string>();
        var installSwitchLog = new List<string>();

        try
        {
            await vm.InitializeAsync();
            await WaitForIdleAsync(400);

            // Capture Overview + Watchers expanded
            vm.SelectedTabIndex = 0;
            await CaptureAsync(window, outputDir, "01_overview.png", captured);
            CheckTopBarAndCombos(window, "overview_1220", comboChecks, overlapFindings);

            vm.ToggleWatchersExpandedCommand.Execute(null);
            await CaptureAsync(window, outputDir, "01b_overview_watchers.png", captured);
            vm.ToggleWatchersExpandedCommand.Execute(null);

            // Test Catalog + filter + search
            vm.SelectedTabIndex = 1;
            for (int i = 0; i < 60 && vm.IsCatalogLoading; i++)
                await Task.Delay(250);
            await WaitForIdleAsync(300);
            await CaptureAsync(window, outputDir, "02_catalog.png", captured);
            CheckTopBarAndCombos(window, "catalog_1220", comboChecks, overlapFindings);
            await ScrollToBottomAndVerifyAsync(window, outputDir, "02_catalog_bottom.png", "catalog_1220", captured, scrollChecks, errors);

            vm.SetCatalogCategoryCommand.Execute("Plugins");
            vm.CatalogSearchText = "tuner";
            await CaptureAsync(window, outputDir, "02b_catalog_filtered.png", captured);
            vm.ClearCatalogSearchCommand.Execute(null);
            vm.SetCatalogCategoryCommand.Execute("All");

            // Test Install Mods + non-destructive dummy DLL preview
            vm.SelectedTabIndex = 2;
            await CaptureAsync(window, outputDir, "03_install_mods.png", captured);
            var tempDll = Path.Combine(Path.GetTempPath(), $"FM27PatchGuardQaDummy_{Guid.NewGuid():N}.dll");
            try
            {
                await File.WriteAllBytesAsync(tempDll, [0x4D, 0x5A, 0x90, 0x00]);
                await vm.InspectModSourceAsync(tempDll);
                await CaptureAsync(window, outputDir, "03b_install_preview.png", captured);
                vm.ClearPendingPreviewCommand.Execute(null);
            }
            catch (Exception ex)
            {
                errors.Add($"Install preview check failed: {ex.Message}");
            }
            finally
            {
                try { if (File.Exists(tempDll)) File.Delete(tempDll); } catch { }
            }

            // Patch Guard
            vm.SelectedTabIndex = 3;
            await CaptureAsync(window, outputDir, "04_patch_guard.png", captured);
            await ScrollToBottomAndVerifyAsync(window, outputDir, "04_patch_guard_bottom.png", "patch_guard_1220", captured, scrollChecks, errors);

            // Plugins (all 3 sub-tabs)
            vm.SelectedTabIndex = 4;
            vm.SelectPluginsSubTabCommand.Execute("0");
            await CaptureAsync(window, outputDir, "05a_plugins_list.png", captured);
            await ScrollToBottomAndVerifyAsync(window, outputDir, "05a_plugins_bottom.png", "plugins_list_1220", captured, scrollChecks, errors);
            vm.SelectPluginsSubTabCommand.Execute("1");
            await CaptureAsync(window, outputDir, "05b_plugins_config.png", captured);
            CheckTopBarAndCombos(window, "plugins_config_1220", comboChecks, overlapFindings);
            vm.ViewBepInExLogCommand.Execute(null);
            if (!vm.IsPluginsLogSubTab)
                errors.Add("ViewBepInExLogCommand did not switch to Live Logs sub-tab.");
            await CaptureAsync(window, outputDir, "05c_plugins_logs.png", captured);

            // Graphics & Data (all 4 sub-tabs)
            vm.SelectedTabIndex = 5;
            vm.SelectGraphicsSubTabCommand.Execute("0");
            await CaptureAsync(window, outputDir, "06a_graphics_packs.png", captured);
            vm.SelectGraphicsSubTabCommand.Execute("1");
            await CaptureAsync(window, outputDir, "06b_graphics_editor.png", captured);
            await ScrollToBottomAndVerifyAsync(window, outputDir, "06b_graphics_editor_bottom.png", "graphics_editor_1220", captured, scrollChecks, errors);
            vm.SelectGraphicsSubTabCommand.Execute("2");
            await CaptureAsync(window, outputDir, "06c_graphics_lookup.png", captured);
            CheckTopBarAndCombos(window, "graphics_lookup_1220", comboChecks, overlapFindings);
            vm.SelectGraphicsSubTabCommand.Execute("3");
            await CaptureAsync(window, outputDir, "06d_graphics_audit.png", captured);

            // Saves & Modpacks (both sub-tabs)
            vm.SelectedTabIndex = 6;
            vm.SelectSavesSubTabCommand.Execute("0");
            await CaptureAsync(window, outputDir, "07a_saves_list.png", captured);
            vm.SelectSavesSubTabCommand.Execute("1");
            await CaptureAsync(window, outputDir, "07b_saves_modpacks.png", captured);

            // Diagnostics (both sub-tabs)
            vm.SelectedTabIndex = 7;
            vm.SelectDiagnosticsSubTabCommand.Execute("0");
            await CaptureAsync(window, outputDir, "08a_diagnostics_crash.png", captured);
            vm.SelectDiagnosticsSubTabCommand.Execute("1");
            await CaptureAsync(window, outputDir, "08b_diagnostics_bundle.png", captured);

            // Narrow minimum-size stress test (1060x640)
            window.Width = 1060;
            window.Height = 640;
            for (int i = 0; i < 40 && window.Bounds.Width > 1065; i++)
                await Task.Delay(50);
            vm.SelectedTabIndex = 0;
            await WaitForIdleAsync(400);
            window.UpdateLayout();
            await CaptureAsync(window, outputDir, "09_narrow_1060x640.png", captured);
            CheckTopBarAndCombos(window, "overview_1060", comboChecks, overlapFindings);

            vm.SelectedTabIndex = 1;
            await WaitForIdleAsync(300);
            window.UpdateLayout();
            await CaptureAsync(window, outputDir, "09b_catalog_narrow.png", captured);
            CheckTopBarAndCombos(window, "catalog_1060", comboChecks, overlapFindings);

            // Restore default size, capture Toast + Drag Overlay
            window.Width = 1220;
            window.Height = 740;
            for (int i = 0; i < 40 && window.Bounds.Width < 1215; i++)
                await Task.Delay(50);
            vm.SelectedTabIndex = 0;
            await WaitForIdleAsync(400);
            window.UpdateLayout();
            vm.ShowToast("Saved plugin config.");
            await CaptureAsync(window, outputDir, "10a_toast.png", captured);
            vm.DismissToastCommand.Execute(null);

            vm.IsDragOver = true;
            await CaptureAsync(window, outputDir, "10b_drag_overlay.png", captured);
            vm.IsDragOver = false;

            // Multi-install switch verification
            if (vm.Installations.Count > 1)
            {
                var original = vm.SelectedInstallation;
                foreach (var install in vm.Installations.ToArray())
                {
                    vm.SelectedInstallation = install;
                    await WaitForIdleAsync(700);
                    installSwitchLog.Add($"Switched to {install.DisplayLabel} -> Storefront='{vm.StorefrontLabel}', Path='{vm.InstallPath}'");
                }
                vm.SelectedInstallation = original;
                await WaitForIdleAsync(600);
            }
            else
            {
                installSwitchLog.Add($"Only {vm.Installations.Count} install(s) detected.");
            }
        }
        catch (Exception ex)
        {
            errors.Add(ex.ToString());
        }

        // Fail if any ComboBox leaked a raw C# record ToString()
        foreach (var item in comboChecks)
        {
            var json = JsonSerializer.Serialize(item);
            if (json.Contains("GameInstallation {") || json.Contains(" = "))
                errors.Add($"ComboBox leaked raw record text: {json}");
        }

        var report = new
        {
            GeneratedUtc = DateTimeOffset.UtcNow,
            WindowSize = $"{window.Width}x{window.Height}",
            InstallsDetected = vm.Installations.Count,
            InstallSwitchLog = installSwitchLog,
            CapturedFiles = captured,
            ComboBoxChecks = comboChecks,
            ScrollChecks = scrollChecks,
            OverlapFindings = overlapFindings,
            Errors = errors
        };

        var reportPath = Path.Combine(outputDir, "qa_report.json");
        await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

        desktop.Shutdown(errors.Count > 0 || overlapFindings.Count > 0 ? 1 : 0);
    }

    private static async Task ScrollToBottomAndVerifyAsync(
        MainWindow window,
        string outputDir,
        string fileName,
        string screenTag,
        List<string> captured,
        List<object> scrollChecks,
        List<string> errors)
    {
        window.UpdateLayout();
        var candidates = window.GetVisualDescendants()
            .OfType<ScrollViewer>()
            .Where(sv => sv.IsEffectivelyVisible)
            .Select(sv => (Viewer: sv, Rect: GetWindowRect(sv, window)))
            .Where(x => x.Rect is { Left: >= 220, Top: >= 54, Height: > 80 })
            .OrderByDescending(x => x.Viewer.Extent.Height - x.Viewer.Viewport.Height)
            .ToList();

        if (candidates.Count == 0)
        {
            errors.Add($"[{screenTag}] No visible content ScrollViewer found.");
            scrollChecks.Add(new { Screen = screenTag, Found = false });
            return;
        }

        var sv = candidates[0].Viewer;
        double extentH = Math.Round(sv.Extent.Height, 1);
        double viewportH = Math.Round(sv.Viewport.Height, 1);
        double maxOffset = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
        double beforeY = Math.Round(sv.Offset.Y, 1);

        if (maxOffset > 1)
        {
            sv.ScrollToEnd();
            await WaitForIdleAsync(260);
            window.UpdateLayout();
            sv.ScrollToEnd();
            await WaitForIdleAsync(160);
            window.UpdateLayout();
        }

        double afterY = Math.Round(sv.Offset.Y, 1);
        bool canScroll = maxOffset > 1;
        bool didScroll = afterY > 0;

        scrollChecks.Add(new
        {
            Screen = screenTag,
            Found = true,
            ExtentHeight = extentH,
            ViewportHeight = viewportH,
            MaxOffset = Math.Round(maxOffset, 1),
            BeforeOffsetY = beforeY,
            AfterOffsetY = afterY,
            CanScroll = canScroll,
            DidScroll = didScroll
        });

        await CaptureAsync(window, outputDir, fileName, captured);

        if (canScroll && !didScroll)
            errors.Add($"[{screenTag}] ScrollViewer had overflow ({extentH} > {viewportH}) but failed to scroll (Offset.Y={afterY}).");

        if (didScroll)
        {
            sv.Offset = new Vector(sv.Offset.X, 0);
            await WaitForIdleAsync(120);
        }
    }

    private static async Task CaptureAsync(MainWindow window, string outputDir, string fileName, List<string> captured)
    {
        await WaitForIdleAsync(220);
        window.UpdateLayout();
        var bounds = window.Bounds;
        int w = Math.Max(1, (int)Math.Ceiling(bounds.Width));
        int h = Math.Max(1, (int)Math.Ceiling(bounds.Height));
        using var rtb = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96, 96));
        rtb.Render(window);
        var path = Path.Combine(outputDir, fileName);
        rtb.Save(path);
        captured.Add(fileName);
    }

    private static async Task WaitForIdleAsync(int delayMs)
    {
        await Task.Delay(delayMs);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
        await Task.Delay(80);
    }

    private static void CheckTopBarAndCombos(
        MainWindow window,
        string screenTag,
        List<object> comboChecks,
        List<string> overlapFindings)
    {
        foreach (var cb in window.GetVisualDescendants().OfType<ComboBox>())
        {
            if (!cb.IsEffectivelyVisible)
                continue;

            var text = cb.SelectedItem?.ToString() ?? "<null>";
            var rect = GetWindowRect(cb, window);
            comboChecks.Add(new
            {
                Screen = screenTag,
                SelectedText = text,
                Width = Math.Round(cb.Bounds.Width, 1),
                Left = rect is null ? -1 : Math.Round(rect.Value.Left, 1),
                Right = rect is null ? -1 : Math.Round(rect.Value.Right, 1)
            });

            if (text.Contains('{') || text.Contains(" = "))
                overlapFindings.Add($"[{screenTag}] Raw ComboBox ToString leak: {text}");
        }

        // Check right-aligned top bar buttons vs left controls in the same top band (y < 60)
        var topButtons = window.GetVisualDescendants()
            .OfType<Control>()
            .Where(c => c.IsEffectivelyVisible && c is Button or ComboBox)
            .Select(c => (Control: c, Rect: GetWindowRect(c, window)))
            .Where(x => x.Rect is { Top: >= 0, Bottom: <= 62 })
            .ToList();

        for (int i = 0; i < topButtons.Count; i++)
        {
            for (int j = i + 1; j < topButtons.Count; j++)
            {
                var a = topButtons[i];
                var b = topButtons[j];
                if (a.Control.IsVisualAncestorOf(b.Control) || b.Control.IsVisualAncestorOf(a.Control))
                    continue;

                var ra = a.Rect!.Value;
                var rb = b.Rect!.Value;
                var intersect = ra.Intersect(rb);
                if (intersect.Width > 1 && intersect.Height > 1)
                {
                    overlapFindings.Add($"[{screenTag}] Top bar overlap ({intersect.Width:0.0}px): {Describe(a.Control)} <-> {Describe(b.Control)}");
                }
            }
        }
    }

    private static Rect? GetWindowRect(Visual visual, Visual root)
    {
        var origin = visual.TranslatePoint(new Point(0, 0), root);
        if (origin is null) return null;
        return new Rect(origin.Value, visual.Bounds.Size);
    }

    private static string Describe(Control c) => c switch
    {
        Button b => $"Button('{b.Content}')",
        ComboBox cb => $"ComboBox('{cb.SelectedItem}')",
        _ => c.GetType().Name
    };
}
