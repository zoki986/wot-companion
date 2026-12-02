using System.IO.Compression;
using Microsoft.AspNetCore.ResponseCompression;

namespace WotCompanion.Web;

/// <summary>Brotli/gzip for the page and the data files: the all-tanks table loads every nation file.</summary>
public static class Compression
{
    public static IServiceCollection AddAppCompression(this IServiceCollection services)
    {
        services.AddResponseCompression(o =>
        {
            // App Service terminates TLS in front of the app; the data is public except account.json,
            // which reflects no request input, so compressing over HTTPS is safe here.
            o.EnableForHttps = true;
            o.Providers.Add<BrotliCompressionProvider>();
            o.Providers.Add<GzipCompressionProvider>();
            o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["application/json"]);
        });
        services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
        services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
        return services;
    }
}
