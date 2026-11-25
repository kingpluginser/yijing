using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using Yijing.Services;

// Runs before App.OnStartup; no settings, credentials, or network clients are opened.
public static class StartupHook
{
    public static void Initialize()
    {
        AssemblyLoadContext.Default.Resolving += (_, name) =>
        {
            var file = Path.Combine(AppContext.BaseDirectory, name.Name + ".dll");
            return File.Exists(file) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(file) : null;
        };
        var marker = Environment.GetEnvironmentVariable("YIJING_PORTABLE_PROBE_OUTPUT")
            ?? throw new InvalidOperationException("Probe output path is required.");
        Exception? error = null;
        object? evidence = null;
        var thread = new Thread(() =>
        {
            try { evidence = Run(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        File.WriteAllText(marker, JsonSerializer.Serialize(error is null ? evidence
            : new { Error = error.ToString() }, new JsonSerializerOptions { WriteIndented = true }));
        Environment.Exit(error is null ? 0 : 1);
    }

    private static object Run()
    {
        var fixture = Path.Combine(Path.GetDirectoryName(typeof(StartupHook).Assembly.Location)!, "ocr-bilingual.png");
        using var stream = File.OpenRead(fixture);
        var image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        image.Freeze();
        var blocks = new WindowsOcrService().RecognizeAsync(image, CancellationToken.None).GetAwaiter().GetResult();
        var text = string.Join("\n", blocks.Select(block => block.Text));
        if (!text.Contains("Hello portable world") || !text.Replace(" ", "").Contains("离线中文识别"))
            throw new InvalidOperationException("Offline OCR did not recognize the fixed fixture: " + text);
        var core = typeof(object).Assembly.Location;
        var desktop = typeof(Window).Assembly.Location;
        if (!core.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase)
            || !desktop.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Runtime was not loaded from the extracted folder.");
        var modules = Process.GetCurrentProcess().Modules.Cast<ProcessModule>()
            .Where(module => new[] { "tesseract50.dll", "leptonica-1.82.0.dll", "msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll" }
                .Contains(module.ModuleName, StringComparer.OrdinalIgnoreCase))
            .ToDictionary(module => module.ModuleName, module => module.FileName);
        if (modules.Count != 5 || modules.Values.Any(file => !file.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Native dependencies were not all loaded from the extracted folder: " + JsonSerializer.Serialize(modules));
        return new { Runtime = RuntimeInformation.FrameworkDescription, Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            Core = core, Desktop = desktop, Modules = modules, Text = text,
            Blocks = blocks.Select(block => new { block.Id, block.Text, X = block.Bounds.X, Y = block.Bounds.Y, block.Bounds.Width, block.Bounds.Height }) };
    }
}
