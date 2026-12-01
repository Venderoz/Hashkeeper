using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Hashkeeper.Crypto;
using Hashkeeper.KdfLab;

// Module 2 lab: how much does Argon2id slow down an offline dictionary attack on a stolen vault?
//
// Threat model: the attacker has a copy of the vault metadata (salt + wrapped Vault Key, see docs/crypto.md §4 and §6)
// and checks password guesses offline. A guess is right when the Vault Key unwraps (the Poly1305 tag verifies).
// Everything runs on synthetic data on this machine; no real vault or password is touched.
//
// Usage: dotnet run -c Release --project tools/Hashkeeper.KdfLab -- [--runs N] [--dict N] [--out report.md]

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.OutputEncoding = Encoding.UTF8;

var runs = Math.Max(1, IntOption(args, "--runs", 15));
var dictionarySize = IntOption(args, "--dict", 40);
var outPath = StringOption(args, "--out");

var report = new StringBuilder();
void Line(string text = "")
{
    Console.WriteLine(text);
    report.AppendLine(text);
}

var main = new[] { Kdf.Sha256, Kdf.Pbkdf2, Kdf.HashkeeperDefault };

Line("# Hashkeeper KDF lab: results");
Line();
Line($"- Date (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm}");
Line($"- OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
Line($"- CPU: {CpuName()}, {Environment.ProcessorCount} logical cores");
Line($"- Runtime: {RuntimeInformation.FrameworkDescription}");
Line($"- Runs per measurement: {runs} (after 1 warm-up), dictionary size: {dictionarySize}");
Line();

// T1: cost of one guess, single thread.
Line("## T1. Cost of one guess (single thread)");
Line();
Line("| KDF | Parameters | Median [ms] | Min [ms] | Max [ms] | Guesses/s (1 core) | Slower than SHA-256 |");
Line("|---|---|---:|---:|---:|---:|---:|");
var salt = RandomNumberGenerator.GetBytes(Argon2idMasterKeyDeriver.SaltSize);
var timings = new Dictionary<Kdf, Timing>();
double? baseline = null;
foreach (var kdf in main)
{
    // One SHA-256 call is below the timer resolution, so it is timed in batches of 10 000.
    var timing = Measure(kdf, salt, runs, batch: kdf == Kdf.Sha256 ? 10_000 : 1);
    timings[kdf] = timing;
    baseline ??= timing.MedianMs;
    Line($"| {kdf.Name} | {kdf.Parameters} | {Ms(timing.MedianMs)} | {Ms(timing.MinMs)} | {Ms(timing.MaxMs)} | " +
        $"{1000 / timing.MedianMs:N1} | {timing.MedianMs / baseline.Value:N0}× |");
}

Line();

// T2: simulated dictionary attack on a synthetic vault. The real password is the last candidate (worst case for the attacker).
Line("## T2. Dictionary attack on a synthetic vault (single thread)");
Line();
var dictionary = BuildDictionary(dictionarySize);
var secret = dictionary[^1];
Line($"Dictionary: {dictionary.Count} candidates, the vault password is the last one (`{secret}`).");
Line();
Line("| KDF | Guesses | Found | Time [s] | Guesses/s |");
Line("|---|---:|:---:|---:|---:|");
foreach (var kdf in main)
{
    var vault = SyntheticVault.Create(kdf, secret);
    var stopwatch = Stopwatch.StartNew();
    var (found, guesses) = vault.Attack(dictionary);
    stopwatch.Stop();
    Line($"| {kdf} | {guesses} | {(found == secret ? "yes" : "NO")} | {stopwatch.Elapsed.TotalSeconds:N4} | " +
        $"{guesses / stopwatch.Elapsed.TotalSeconds:N1} |");
}

Line();

// T3: all cores at once. Argon2id needs m of RAM per guess in flight, so parallel guessing costs memory.
var cores = Environment.ProcessorCount;
Line($"## T3. Parallel guessing on all {cores} cores and peak memory");
Line();
Line("| KDF | Guesses | Time [s] | Guesses/s | Peak extra RAM [MiB] |");
Line("|---|---:|---:|---:|---:|");
foreach (var kdf in main)
{
    var guesses = kdf == Kdf.Sha256 ? 20_000_000 : cores * 8;
    var (seconds, peakMiB) = MeasureParallel(kdf, salt, guesses, cores);
    Line($"| {kdf} | {guesses:N0} | {seconds:N2} | {guesses / seconds:N1} | {peakMiB:N0} |");
}

Line();

// T4: Argon2id is tunable. The stored parameters let the defaults rise later (docs/crypto.md §4.2).
Line("## T4. Argon2id cost sweep (single thread)");
Line();
Line("| Parameters | Median [ms] | Relative to v1 default |");
Line("|---|---:|---:|");
var defaultMs = timings[Kdf.HashkeeperDefault].MedianMs;
foreach (var (t, mMiB) in new[] { (3, 64), (6, 64), (3, 128), (3, 256), (4, 512) })
{
    var kdf = Kdf.Argon2id(t, mMiB * 1024);
    var timing = Measure(kdf, salt, Math.Max(3, runs / 3));
    Line($"| {kdf.Parameters} | {Ms(timing.MedianMs)} | {timing.MedianMs / defaultMs:N2}× |");
}

Line();

// T5: how long exhausting common password spaces would take one core of this machine.
Line("## T5. Worst case: time to try a whole password space (1 core of this machine, extrapolated from T1)");
Line();
var spaces = new (string Name, double Size)[]
{
    ("10 000 most common passwords", 1e4),
    ("8 lowercase letters (26^8)", Math.Pow(26, 8)),
    ("8 letters + digits (62^8)", Math.Pow(62, 8)),
    ("4 Diceware words (7776^4)", Math.Pow(7776, 4)),
};
Line("| Password space | Size | " + string.Join(" | ", main.Select(k => k.Name)) + " |");
Line("|---|---:|" + string.Concat(main.Select(_ => "---:|")));
foreach (var (name, size) in spaces)
{
    Line($"| {name} | {size:0.0E+0} | " +
        string.Join(" | ", main.Select(k => Duration(size * timings[k].MedianMs / 1000))) + " |");
}

Line();

// T6: the deriver refuses parameters below the v1 minimums, so a malicious server cannot downgrade the KDF.
Line("## T6. Downgrade attempts");
Line();
Line("| Requested parameters | Result |");
Line("|---|---|");
foreach (var (t, m) in new[] { (1, 65536), (3, 8192), (1, 1024), (17, 65536), (3, 2 * 1024 * 1024) })
{
    string result;
    try
    {
        Argon2idMasterKeyDeriver.DeriveMasterKey("x", salt, t, m);
        result = "ACCEPTED";
    }
    catch (ArgumentOutOfRangeException e)
    {
        result = $"rejected ({e.ParamName})";
    }

    Line($"| t = {t}, m = {m / 1024} MiB | {result} |");
}

if (outPath is not null)
{
    File.WriteAllText(outPath, report.ToString());
    Console.Error.WriteLine($"Report written to {outPath}");
}

return;

static Timing Measure(Kdf kdf, byte[] salt, int runs, int batch = 1)
{
    kdf.Derive("warm-up", salt);
    var samples = new double[runs];
    for (var i = 0; i < runs; i++)
    {
        var passwords = Enumerable.Range(0, batch).Select(j => $"guess-{i}-{j}").ToArray();
        var start = Stopwatch.GetTimestamp();
        foreach (var password in passwords)
        {
            kdf.Derive(password, salt);
        }

        samples[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds / batch;
    }

    Array.Sort(samples);
    return new Timing(samples[runs / 2], samples[0], samples[^1]);
}

static (double Seconds, double PeakExtraMiB) MeasureParallel(Kdf kdf, byte[] salt, int guesses, int cores)
{
    // Each core gets one contiguous slice of precomputed inputs, so cheap KDFs are not dominated by scheduling overhead.
    var passwords = Enumerable.Range(0, guesses).Select(i => $"guess-{i}").ToArray();
    var perCore = (guesses + cores - 1) / cores;
    void Run(int count) => Parallel.For(0, cores, new ParallelOptions { MaxDegreeOfParallelism = cores }, core =>
    {
        var end = Math.Min(count, (core + 1) * perCore);
        for (var i = core * perCore; i < end; i++)
        {
            kdf.Derive(passwords[i], salt);
        }
    });

    // Warm-up: starts the pool threads and lets the native allocator settle.
    Run(Math.Min(guesses, cores));
    GC.Collect();
    GC.WaitForPendingFinalizers();

    using var process = Process.GetCurrentProcess();
    process.Refresh();
    var before = process.WorkingSet64;
    var peak = before;

    using var stop = new CancellationTokenSource();
    var sampler = Task.Run(() =>
    {
        while (!stop.IsCancellationRequested)
        {
            process.Refresh();
            peak = Math.Max(peak, process.WorkingSet64);
            Thread.Sleep(2);
        }
    });

    var stopwatch = Stopwatch.StartNew();
    Run(guesses);
    stopwatch.Stop();
    stop.Cancel();
    sampler.Wait();

    return (stopwatch.Elapsed.TotalSeconds, Math.Max(0, peak - before) / (1024.0 * 1024.0));
}

static List<string> BuildDictionary(int size)
{
    // Typical weak Polish and English passwords; the vault password is appended last.
    string[] words = ["haslo", "password", "qwerty", "kochamcie", "polska", "zaq12wsx", "dragon", "monika", "marcin", "football"];
    string[] suffixes = ["", "1", "123", "2026", "!", "1!"];
    var candidates = words.SelectMany(w => suffixes.Select(s => w + s)).Take(Math.Max(1, size - 1)).ToList();
    candidates.Add("Gliwice2026!");
    return candidates;
}

static string Ms(double ms) => ms < 0.01 ? ms.ToString("0.00000") : ms.ToString("N2");

static string Duration(double seconds) => seconds switch
{
    < 1 => $"{seconds * 1000:N1} ms",
    < 60 => $"{seconds:N1} s",
    < 3600 => $"{seconds / 60:N1} min",
    < 86400 => $"{seconds / 3600:N1} h",
    < 365.25 * 86400 => $"{seconds / 86400:N1} days",
    < 100 * 365.25 * 86400 => $"{seconds / (365.25 * 86400):N1} years",
    < 1e6 * 365.25 * 86400 => $"{seconds / (365.25 * 86400):N0} years",
    _ => $"{seconds / (365.25 * 86400):0.0E+0} years",
};

static string CpuName()
{
    try
    {
        if (OperatingSystem.IsMacOS())
        {
            using var sysctl = Process.Start(new ProcessStartInfo("sysctl", "-n machdep.cpu.brand_string")
            {
                RedirectStandardOutput = true,
            })!;
            return sysctl.StandardOutput.ReadToEnd().Trim();
        }

        if (OperatingSystem.IsLinux())
        {
            return File.ReadLines("/proc/cpuinfo").First(l => l.StartsWith("model name", StringComparison.Ordinal)).Split(':')[1].Trim();
        }
    }
    catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
    {
        // Fall through to the environment variable or "unknown".
    }

    return Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? RuntimeInformation.ProcessArchitecture.ToString();
}

static int IntOption(string[] args, string name, int fallback)
{
    var value = StringOption(args, name);
    return value is null ? fallback : int.Parse(value, CultureInfo.InvariantCulture);
}

static string? StringOption(string[] args, string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

internal sealed record Timing(double MedianMs, double MinMs, double MaxMs);
