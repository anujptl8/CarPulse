using CarPulse.Core.Services;

namespace CarPulse.App.Services;

public sealed class CarCatalogClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private readonly SemaphoreSlim _lock = new(1, 1);
    private CatalogDataset? _memoryCache;

    private string CurrentCachePath => Path.Combine(FileSystem.AppDataDirectory, "indian_cars_catalogue.json");
    private string DetailedCachePath => Path.Combine(FileSystem.AppDataDirectory, "indian_cars_specs_final.csv");
    private string HistoricalCachePath => Path.Combine(FileSystem.AppDataDirectory, "indian_cars_historical.csv");

    static CarCatalogClient()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("CarPulse-App");
    }

    public async Task<(CatalogDataset? Dataset, string StatusMessage, bool FromCache)> LoadOrFetchAsync(bool forceRefresh = false)
    {
        await _lock.WaitAsync();
        try
        {
            if (!forceRefresh && _memoryCache != null && _memoryCache.Models.Count > 0)
                return (_memoryCache, $"Loaded {_memoryCache.Models.Count} models (incl. older) · {_memoryCache.Attribution}", true);

            CatalogDataset? current = null;
            List<CatalogModel>? detailed = null;
            List<CatalogModel>? historical = null;
            var currentPath = CurrentCachePath;
            var detailedPath = DetailedCachePath;
            var historicalPath = HistoricalCachePath;

            if (!forceRefresh)
            {
                current = await TryLoadCachedCurrentAsync(currentPath);
                detailed = await TryLoadCachedDetailedAsync(detailedPath);
                historical = await TryLoadCachedHistoricalAsync(historicalPath);
                if (current != null && detailed is { Count: > 0 } && historical is { Count: > 0 })
                {
                    _memoryCache = await Task.Run(() => IndianCarCatalogService.MergeCatalogs(current, historical, detailed));
                    return (_memoryCache, $"Cached ({_memoryCache.DataAsOf}) · {_memoryCache.Attribution}", true);
                }
            }

            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
            {
                if (current != null || detailed is { Count: > 0 } || historical is { Count: > 0 })
                {
                    _memoryCache = await Task.Run(() => IndianCarCatalogService.MergeCatalogs(current, historical, detailed));
                    return (_memoryCache, "Offline — using cached India car catalog.", true);
                }
                return (_memoryCache, "Offline — showing built-in India brand & model list.", false);
            }

            // Fetch current VariantWise catalog + detailed India specs CSV (incl. AGS/AMT & tyre sizes) + historical CSV.
            var currentTask = FetchTextTrustedAsync(IndianCarCatalogService.CatalogueUrl);
            var detailedTask = FetchTextTrustedAsync(IndianCarCatalogService.DetailedSpecsCsvUrl);
            var historicalTask = FetchTextTrustedAsync(IndianCarCatalogService.HistoricalCsvUrl);
            await Task.WhenAll(currentTask, detailedTask, historicalTask);

            var currentJson = await currentTask;
            if (!string.IsNullOrWhiteSpace(currentJson))
            {
                try
                {
                    var parsedCurrent = await Task.Run(() => IndianCarCatalogService.ParseCatalogueJson(currentJson));
                    if (parsedCurrent.Models.Count > 0)
                    {
                        var dir = Path.GetDirectoryName(currentPath);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        await File.WriteAllTextAsync(currentPath, currentJson);
                        current = parsedCurrent;
                    }
                }
                catch { }
            }
            current ??= await TryLoadCachedCurrentAsync(currentPath);

            var detailedCsv = await detailedTask;
            if (!string.IsNullOrWhiteSpace(detailedCsv))
            {
                try
                {
                    var parsedDetailed = await Task.Run(() => IndianCarCatalogService.ParseDetailedSpecsCsv(detailedCsv));
                    if (parsedDetailed.Count > 0)
                    {
                        var dir = Path.GetDirectoryName(detailedPath);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        await File.WriteAllTextAsync(detailedPath, detailedCsv);
                        detailed = parsedDetailed;
                    }
                }
                catch { }
            }
            detailed ??= await TryLoadCachedDetailedAsync(detailedPath);

            var histCsv = await historicalTask;
            if (!string.IsNullOrWhiteSpace(histCsv))
            {
                try
                {
                    var parsedHist = await Task.Run(() => IndianCarCatalogService.ParseHistoricalCsv(histCsv));
                    if (parsedHist.Count > 0)
                    {
                        var dir = Path.GetDirectoryName(historicalPath);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        await File.WriteAllTextAsync(historicalPath, histCsv);
                        historical = parsedHist;
                    }
                }
                catch { }
            }
            historical ??= await TryLoadCachedHistoricalAsync(historicalPath);

            if (current == null && (detailed == null || detailed.Count == 0) && (historical == null || historical.Count == 0))
                return (_memoryCache, "Could not download car catalogs. Using built-in list.", _memoryCache != null);

            _memoryCache = await Task.Run(() => IndianCarCatalogService.MergeCatalogs(current, historical, detailed));
            var countLabel = $"{_memoryCache.Models.Count} models";
            var srcNote = (detailed is { Count: > 0 } || historical is { Count: > 0 }) ? "incl. older & diesel" : "current";
            return (_memoryCache, $"Updated ({countLabel}, {srcNote}) · {_memoryCache.Attribution}", false);
        }
        catch (Exception ex)
        {
            return (_memoryCache, $"Fetch failed ({ex.Message}). Using built-in list.", _memoryCache != null);
        }
        finally
        {
            _lock.Release();
        }
    }

    private static async Task<CatalogDataset?> TryLoadCachedCurrentAsync(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var json = await File.ReadAllTextAsync(path);
            var parsed = await Task.Run(() => IndianCarCatalogService.ParseCatalogueJson(json));
            return parsed.Models.Count > 0 ? parsed : null;
        }
        catch { return null; }
    }

    private static async Task<List<CatalogModel>?> TryLoadCachedDetailedAsync(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var csv = await File.ReadAllTextAsync(path);
            var parsed = await Task.Run(() => IndianCarCatalogService.ParseDetailedSpecsCsv(csv));
            return parsed.Count > 0 ? parsed : null;
        }
        catch { return null; }
    }

    private static async Task<List<CatalogModel>?> TryLoadCachedHistoricalAsync(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var csv = await File.ReadAllTextAsync(path);
            var parsed = await Task.Run(() => IndianCarCatalogService.ParseHistoricalCsv(csv));
            return parsed.Count > 0 ? parsed : null;
        }
        catch { return null; }
    }

    private static async Task<string?> FetchTextTrustedAsync(string url)
    {
        if (!IndianCarCatalogService.IsTrustedCatalogUrl(url)) return null;
        try
        {
            using var resp = await Http.GetAsync(url);
            if (!resp.IsSuccessStatusCode) return null;
            if (resp.RequestMessage?.RequestUri != null &&
                !IndianCarCatalogService.IsTrustedCatalogUrl(resp.RequestMessage.RequestUri.ToString()))
                return null;
            return await resp.Content.ReadAsStringAsync();
        }
        catch
        {
            return null;
        }
    }
}
