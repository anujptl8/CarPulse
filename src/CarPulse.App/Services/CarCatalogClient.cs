using CarPulse.Core.Services;

namespace CarPulse.App.Services;

public sealed class CarCatalogClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private readonly SemaphoreSlim _lock = new(1, 1);
    private CatalogDataset? _memoryCache;

    private string CachePath => Path.Combine(FileSystem.AppDataDirectory, "indian_cars_catalogue.json");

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
                return (_memoryCache, $"Loaded {_memoryCache.Models.Count} models · {_memoryCache.Attribution}", true);

            if (!forceRefresh && File.Exists(CachePath))
            {
                try
                {
                    var cachedJson = await File.ReadAllTextAsync(CachePath);
                    var cached = IndianCarCatalogService.ParseCatalogueJson(cachedJson);
                    if (cached.Models.Count > 0)
                    {
                        _memoryCache = cached;
                        return (cached, $"Cached ({cached.DataAsOf}) · {cached.Attribution}", true);
                    }
                }
                catch { }
            }

            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
            {
                return (_memoryCache, "Offline — showing built-in India brand & model list.", _memoryCache != null);
            }

            if (!IndianCarCatalogService.IsTrustedCatalogUrl(IndianCarCatalogService.CatalogueUrl))
                return (_memoryCache, "Catalog URL is not trusted.", false);

            using var resp = await Http.GetAsync(IndianCarCatalogService.CatalogueUrl);
            if (!resp.IsSuccessStatusCode)
                return (_memoryCache, $"Could not fetch catalog (HTTP {(int)resp.StatusCode}). Using built-in list.", _memoryCache != null);

            if (resp.RequestMessage?.RequestUri != null &&
                !IndianCarCatalogService.IsTrustedCatalogUrl(resp.RequestMessage.RequestUri.ToString()))
                return (_memoryCache, "Catalog redirected to an untrusted host.", _memoryCache != null);

            var json = await resp.Content.ReadAsStringAsync();
            var parsed = IndianCarCatalogService.ParseCatalogueJson(json);
            if (parsed.Models.Count == 0)
                return (_memoryCache, "Downloaded catalog was empty. Using built-in list.", _memoryCache != null);

            Directory.CreateDirectory(FileSystem.AppDataDirectory);
            await File.WriteAllTextAsync(CachePath, json);
            _memoryCache = parsed;
            return (parsed, $"Updated ({parsed.DataAsOf}) · {parsed.Attribution}", false);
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
}
