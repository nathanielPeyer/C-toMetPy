using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace WeatherMetPyBridge
{
    // -- Raw NWS observation models (subset of what the API returns) -----------

    public class NwsObservationResponse
    {
        [JsonPropertyName("properties")]
        public NwsProperties? Properties { get; set; }
    }

    public class NwsProperties
    {
        [JsonPropertyName("timestamp")]
        public string Timestamp { get; set; } = string.Empty;

        [JsonPropertyName("textDescription")]
        public string TextDescription { get; set; } = string.Empty;

        [JsonPropertyName("temperature")]
        public NwsQuantitativeValue? Temperature { get; set; }

        [JsonPropertyName("dewpoint")]
        public NwsQuantitativeValue? Dewpoint { get; set; }

        [JsonPropertyName("windDirection")]
        public NwsQuantitativeValue? WindDirection { get; set; }

        [JsonPropertyName("windSpeed")]
        public NwsQuantitativeValue? WindSpeed { get; set; }

        [JsonPropertyName("windGust")]
        public NwsQuantitativeValue? WindGust { get; set; }

        [JsonPropertyName("barometricPressure")]
        public NwsQuantitativeValue? BarometricPressure { get; set; }

        [JsonPropertyName("seaLevelPressure")]
        public NwsQuantitativeValue? SeaLevelPressure { get; set; }

        [JsonPropertyName("relativeHumidity")]
        public NwsQuantitativeValue? RelativeHumidity { get; set; }

        [JsonPropertyName("visibility")]
        public NwsQuantitativeValue? Visibility { get; set; }
    }

    public class NwsQuantitativeValue
    {
        [JsonPropertyName("value")]
        public double? Value { get; set; }

        [JsonPropertyName("unitCode")]
        public string UnitCode { get; set; } = string.Empty;
    }

    // -- Payload written to JSON for Python ------------------------------------

    public class WeatherInput
    {
        [JsonPropertyName("station_id")]
        public string StationId { get; set; } = string.Empty;

        [JsonPropertyName("station_name")]
        public string StationName { get; set; } = string.Empty;

        [JsonPropertyName("observed_at")]
        public string ObservedAt { get; set; } = string.Empty;

        [JsonPropertyName("description")]
        public string Description { get; set; } = string.Empty;

        // All temperatures in \u00B0C, pressure in Pa, wind speed in km/h
        [JsonPropertyName("temperature_c")]
        public double? TemperatureC { get; set; }

        [JsonPropertyName("dewpoint_c")]
        public double? DewpointC { get; set; }

        [JsonPropertyName("wind_speed_kmh")]
        public double? WindSpeedKmh { get; set; }

        [JsonPropertyName("wind_gust_kmh")]
        public double? WindGustKmh { get; set; }

        [JsonPropertyName("wind_direction_deg")]
        public double? WindDirectionDeg { get; set; }

        [JsonPropertyName("barometric_pressure_pa")]
        public double? BarometricPressurePa { get; set; }

        [JsonPropertyName("sea_level_pressure_pa")]
        public double? SeaLevelPressurePa { get; set; }

        [JsonPropertyName("relative_humidity_pct")]
        public double? RelativeHumidityPct { get; set; }

        [JsonPropertyName("visibility_m")]
        public double? VisibilityM { get; set; }

        [JsonPropertyName("fetched_at")]
        public string FetchedAt { get; set; } = string.Empty;
    }

    // -- Enriched payload returned from Python ---------------------------------

    public class WeatherOutput : WeatherInput
    {
        [JsonPropertyName("processed_by")]
        public string ProcessedBy { get; set; } = string.Empty;

        [JsonPropertyName("processed_at")]
        public string ProcessedAt { get; set; } = string.Empty;

        [JsonPropertyName("temperature_f")]
        public double? TemperatureF { get; set; }

        [JsonPropertyName("dewpoint_f")]
        public double? DewpointF { get; set; }

        [JsonPropertyName("wind_speed_mph")]
        public double? WindSpeedMph { get; set; }

        [JsonPropertyName("wind_speed_ms")]
        public double? WindSpeedMs { get; set; }

        [JsonPropertyName("wind_chill_c")]
        public double? WindChillC { get; set; }

        [JsonPropertyName("wind_chill_f")]
        public double? WindChillF { get; set; }

        [JsonPropertyName("heat_index_c")]
        public double? HeatIndexC { get; set; }

        [JsonPropertyName("heat_index_f")]
        public double? HeatIndexF { get; set; }

        [JsonPropertyName("apparent_temp_c")]
        public double? ApparentTempC { get; set; }

        [JsonPropertyName("potential_temperature_k")]
        public double? PotentialTemperatureK { get; set; }

        [JsonPropertyName("equivalent_potential_temperature_k")]
        public double? EquivalentPotentialTemperatureK { get; set; }

        [JsonPropertyName("mixing_ratio_g_per_kg")]
        public double? MixingRatioGPerKg { get; set; }

        [JsonPropertyName("specific_humidity_g_per_kg")]
        public double? SpecificHumidityGPerKg { get; set; }

        [JsonPropertyName("vapor_pressure_pa")]
        public double? VaporPressurePa { get; set; }

        [JsonPropertyName("saturation_vapor_pressure_pa")]
        public double? SaturationVaporPressurePa { get; set; }

        [JsonPropertyName("lifted_index")]
        public double? LiftedIndex { get; set; }

        [JsonPropertyName("wind_cardinal")]
        public string WindCardinal { get; set; } = string.Empty;

        [JsonPropertyName("pressure_hpa")]
        public double? PressureHpa { get; set; }

        [JsonPropertyName("visibility_miles")]
        public double? VisibilityMiles { get; set; }

        [JsonPropertyName("metpy_warnings")]
        public List<string> MetpyWarnings { get; set; } = new();
    }

    // -- Entry point -----------------------------------------------------------

    class Program
    {
        // NWS station to query. KVPZ = Valparaiso, IN (Porter County Airport)
        // Change to any 4-letter ICAO station code, e.g. KORD, KMDW, KGYY
        private const string Station = "KVPZ";
        private const string StationName = "Valparaiso / Porter County Airport, IN";

        private const string InputPath = "weather_input.json";
        private const string OutputPath = "weather_output.json";
        private const string PythonScript = "metpy_process.py";

        static async Task Main(string[] args)
        {
            Console.WriteLine("+==============================================+");
            Console.WriteLine("|     C# <-> MetPy Weather Analysis Bridge      |");
            Console.WriteLine("+==============================================+\n");

            // -- 1. Fetch from NWS ---------------------------------------------
            Console.WriteLine($"[C#] Fetching latest observation for {Station} ({StationName})...");
            WeatherInput? input = await FetchLatestObservation(Station, StationName);

            if (input is null)
            {
                Console.Error.WriteLine("[C#] Could not retrieve NWS observation. Aborting.");
                return;
            }

            WriteJson(InputPath, input);
            Console.WriteLine($"[C#] Wrote input JSON  -> {Path.GetFullPath(InputPath)}");
            PrintSection("Raw NWS Observation (C# -> Python)", InputPath);

            // -- 2. Invoke Python / MetPy --------------------------------------
            Console.WriteLine("\n[C#] Invoking MetPy analysis script...\n");
            if (!RunPython(PythonScript, InputPath, OutputPath))
            {
                Console.Error.WriteLine("[C#] Python script failed. Aborting.");
                return;
            }

            // -- 3. Read enriched data back -------------------------------------
            if (!File.Exists(OutputPath))
            {
                Console.Error.WriteLine($"[C#] Output file not found: {OutputPath}");
                return;
            }

            var result = ReadJson<WeatherOutput>(OutputPath);
            PrintSection("MetPy-Enriched Data (Python -> C#)", OutputPath);

            // -- 4. Pretty-print the analysis ----------------------------------
            PrintWeatherReport(result);
        }

        // -- NWS fetch ---------------------------------------------------------

        private static async Task<WeatherInput?> FetchLatestObservation(string station, string stationName)
        {
            using var client = new HttpClient();
            client.DefaultRequestHeaders.Add("User-Agent", "WeatherMetPyBridge/1.0 (edu contact@valpo.edu)");
            client.DefaultRequestHeaders.Add("Accept", "application/geo+json");

            string url = $"https://api.weather.gov/stations/{station}/observations/latest";

            try
            {
                using var httpResponse = await client.GetAsync(url);

                Console.WriteLine($"[C#] NWS HTTP status: {(int)httpResponse.StatusCode} {httpResponse.StatusCode}");

                string raw = await httpResponse.Content.ReadAsStringAsync();

                if (!httpResponse.IsSuccessStatusCode)
                {
                    Console.Error.WriteLine("[C#] NWS returned non-success status. Body preview:");
                    Console.Error.WriteLine(raw.Length > 400 ? raw.Substring(0, 400) : raw);
                    return null;
                }

                if (string.IsNullOrWhiteSpace(raw))
                {
                    Console.Error.WriteLine("[C#] NWS returned an empty response body.");
                    return null;
                }

                var response = System.Text.Json.JsonSerializer.Deserialize<NwsObservationResponse>(raw,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                var p = response?.Properties;
                if (p is null)
                {
                    Console.Error.WriteLine("[C#] NWS response parsed but Properties was null.");
                    return null;
                }

                return new WeatherInput
                {
                    StationId = station,
                    StationName = stationName,
                    ObservedAt = p.Timestamp,
                    Description = p.TextDescription,
                    TemperatureC = p.Temperature?.Value,
                    DewpointC = p.Dewpoint?.Value,
                    WindSpeedKmh = p.WindSpeed?.Value,
                    WindGustKmh = p.WindGust?.Value,
                    WindDirectionDeg = p.WindDirection?.Value,
                    BarometricPressurePa = p.BarometricPressure?.Value,
                    SeaLevelPressurePa = p.SeaLevelPressure?.Value,
                    RelativeHumidityPct = p.RelativeHumidity?.Value,
                    VisibilityM = p.Visibility?.Value,
                    FetchedAt = DateTime.UtcNow.ToString("o")
                };
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[C#] NWS fetch error: {ex.Message}");
                return null;
            }
        }

        // -- Python discovery & launch ----------------------------------------

        /// <summary>
        /// Finds the Python executable by scanning common Windows install paths,
        /// since Visual Studio often launches without the full user PATH.
        /// Set the PYTHON_EXE environment variable to override auto-detection.
        /// </summary>
        private static string? FindPython()
        {
            // Allow explicit override first
            string? envExe = Environment.GetEnvironmentVariable("PYTHON_EXE");
            if (!string.IsNullOrWhiteSpace(envExe) && File.Exists(envExe))
                return envExe;

            // Try names already on the inherited PATH (skip the Windows Store stub)
            foreach (string name in new[] { "python", "python3" })
            {
                try
                {
                    var test = new ProcessStartInfo
                    {
                        FileName = name,
                        Arguments = "--version",
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using var p = Process.Start(test)!;
                    string ver = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    // Real Python prints "Python 3.x.x"; the Store stub exits non-zero
                    if (p.ExitCode == 0 && ver.StartsWith("Python")) return name;
                }
                catch { /* not on PATH */ }
            }

            // Scan common Windows install directories
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string progFiles86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

            var candidates = new List<string>();

            // %LOCALAPPDATA%\Programs\Python\PythonXXX  (standard user install)
            string lpBase = Path.Combine(localApp, "Programs", "Python");
            if (Directory.Exists(lpBase))
                foreach (string d in Directory.GetDirectories(lpBase))
                    candidates.Add(Path.Combine(d, "python.exe"));

            // System-wide installs under Program Files
            foreach (string root in new[] { progFiles, progFiles86 })
            {
                string pyRoot = Path.Combine(root, "Python");
                if (Directory.Exists(pyRoot))
                    foreach (string d in Directory.GetDirectories(pyRoot))
                        candidates.Add(Path.Combine(d, "python.exe"));
            }

            // Conda / Miniconda / Anaconda
            foreach (string root in new[] { userHome, "C:\\" })
                foreach (string dist in new[] { "anaconda3", "miniconda3", "Anaconda3", "Miniconda3" })
                    candidates.Add(Path.Combine(root, dist, "python.exe"));

            foreach (string exe in candidates)
            {
                if (!File.Exists(exe)) continue;
                try
                {
                    var test = new ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = "--version",
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using var p = Process.Start(test)!;
                    p.WaitForExit();
                    if (p.ExitCode == 0) { Console.WriteLine($"[C#] Found Python: {exe}"); return exe; }
                }
                catch { /* skip */ }
            }

            return null;
        }

        private static bool RunPython(string script, string inputPath, string outputPath)
        {
            string? pythonExe = FindPython();
            if (pythonExe is null)
            {
                Console.Error.WriteLine("[C#] Could not locate a Python installation.");
                Console.Error.WriteLine("     Set the PYTHON_EXE environment variable to your python.exe path:");
                Console.Error.WriteLine("     e.g. PYTHON_EXE=C:\\Users\\nate_\\AppData\\Local\\Programs\\Python\\Python312\\python.exe");
                return false;
            }

            var psi = new ProcessStartInfo
            {
                FileName = pythonExe,
                Arguments = $"\"{script}\" \"{inputPath}\" \"{outputPath}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            try
            {
                using var proc = Process.Start(psi)!;
                Console.Write(proc.StandardOutput.ReadToEnd());
                string err = proc.StandardError.ReadToEnd();
                proc.WaitForExit();

                if (!string.IsNullOrWhiteSpace(err))
                    Console.Error.WriteLine($"[Python stderr]\n{err}");

                return proc.ExitCode == 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[C#] Failed to launch Python: {ex.Message}");
                return false;
            }
        }


        // -- JSON helpers ------------------------------------------------------

        private static void WriteJson<T>(string path, T obj)
        {
            var opts = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(path, JsonSerializer.Serialize(obj, opts));
        }

        private static T ReadJson<T>(string path)
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path))
                   ?? throw new InvalidDataException($"Failed to deserialise {path}");
        }

        private static void PrintSection(string label, string path)
        {
            Console.WriteLine($"\n-- {label} --");
            Console.WriteLine(File.ReadAllText(path));
        }

        // -- Human-readable weather report -------------------------------------

        private static string Fmt(double? v, string unit, int dec = 1)
        {
            if (!v.HasValue) return "N/A";
            return v.Value.ToString("F" + dec) + " " + unit;
        }

        private static void PrintWeatherReport(WeatherOutput w)
        {

            Console.WriteLine("\n+==============================================+");
            Console.WriteLine($"|  Weather Report -- {w.StationId,-28}|");
            Console.WriteLine("+==============================================+");
            Console.WriteLine($"  Station   : {w.StationName}");
            Console.WriteLine($"  Observed  : {w.ObservedAt}");
            Console.WriteLine($"  Condition : {w.Description}");
            Console.WriteLine();
            Console.WriteLine("  -- Temperature -----------------------------");
            Console.WriteLine($"  Air Temp         : {Fmt(w.TemperatureC, "\u00b0C")}  /  {Fmt(w.TemperatureF, "\u00b0F")}");
            Console.WriteLine($"  Dewpoint         : {Fmt(w.DewpointC, "\u00b0C")}  /  {Fmt(w.DewpointF, "\u00b0F")}");
            Console.WriteLine($"  Apparent (feels) : {Fmt(w.ApparentTempC, "\u00b0C")}");
            Console.WriteLine($"  Wind Chill       : {Fmt(w.WindChillC, "\u00b0C")}  /  {Fmt(w.WindChillF, "\u00b0F")}");
            Console.WriteLine($"  Heat Index       : {Fmt(w.HeatIndexC, "\u00b0C")}  /  {Fmt(w.HeatIndexF, "\u00b0F")}");
            Console.WriteLine();
            Console.WriteLine("  -- Thermodynamics (MetPy) ------------------");
            Console.WriteLine($"  Potential Temp (theta)     : {Fmt(w.PotentialTemperatureK, "K")}");
            Console.WriteLine($"  Equiv. Pot. Temp (thetae)  : {Fmt(w.EquivalentPotentialTemperatureK, "K")}");
            Console.WriteLine($"  Mixing Ratio           : {Fmt(w.MixingRatioGPerKg, "g/kg", 2)}");
            Console.WriteLine($"  Specific Humidity      : {Fmt(w.SpecificHumidityGPerKg, "g/kg", 2)}");
            Console.WriteLine($"  Vapor Pressure         : {Fmt(w.VaporPressurePa, "Pa", 0)}");
            Console.WriteLine($"  Sat. Vapor Pressure    : {Fmt(w.SaturationVaporPressurePa, "Pa", 0)}");
            Console.WriteLine($"  Relative Humidity      : {Fmt(w.RelativeHumidityPct, "%", 0)}");
            Console.WriteLine();
            Console.WriteLine("  -- Wind -------------------------------------");
            Console.WriteLine($"  Speed   : {Fmt(w.WindSpeedKmh, "km/h")}  /  {Fmt(w.WindSpeedMph, "mph")}  /  {Fmt(w.WindSpeedMs, "m/s")}");
            Console.WriteLine($"  Gust    : {Fmt(w.WindGustKmh, "km/h")}");
            Console.WriteLine($"  Dir     : {Fmt(w.WindDirectionDeg, "\u00B0", 0)}  ({w.WindCardinal})");
            Console.WriteLine();
            Console.WriteLine("  -- Pressure & Visibility --------------------");
            Console.WriteLine($"  Pressure     : {Fmt(w.PressureHpa, "hPa")}");
            Console.WriteLine($"  Visibility   : {Fmt(w.VisibilityMiles, "mi")}");
            Console.WriteLine();
            Console.WriteLine($"  Processed by : {w.ProcessedBy}");
            Console.WriteLine($"  Processed at : {w.ProcessedAt}");

            if (w.MetpyWarnings.Count > 0)
            {
                Console.WriteLine("\n  (!) MetPy Warnings:");
                foreach (var warn in w.MetpyWarnings)
                    Console.WriteLine($"    - {warn}");
            }

            Console.WriteLine("\n==============================================");
        }
    }
}