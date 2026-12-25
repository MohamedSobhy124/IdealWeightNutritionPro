using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;

namespace IdealWeightNutrition.Infrastructure.Storage;

public static class LegacyMediaStaticFilesExtensions
{
    public static IApplicationBuilder UseLegacyMediaStaticFiles(this IApplicationBuilder app)
    {
        var resolver = app.ApplicationServices.GetRequiredService<LegacyWwwRootPathResolver>();
        if (!resolver.Exists)
            return app;

        var wwwRoot = resolver.Path;

        MapFolder(app, Path.Combine(wwwRoot, "videos"), "/videos");
        MapPictures(app, Path.Combine(wwwRoot, "images"), "/images");
        MapPictures(app, Path.Combine(wwwRoot, "Images"), "/Images");

        return app;
    }

    /// <summary>Pictures can be asked for in a smaller size with <c>?w=320</c>; without it nothing changes.</summary>
    private static void MapPictures(IApplicationBuilder app, string physicalPath, string requestPath)
    {
        if (!Directory.Exists(physicalPath))
            return;

        var files = new PhysicalFileProvider(physicalPath);
        var copies = app.ApplicationServices.GetRequiredService<SmallPictures>();
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            if ((HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
                && int.TryParse(request.Query["w"], out var width)
                && request.Path.StartsWithSegments(requestPath, out var file)
                && files.GetFileInfo(file.Value!) is { Exists: true, IsDirectory: false } original
                && await copies.FindAsync(original, width, context.RequestAborted) is { } copy)
            {
                context.Response.Headers.CacheControl = CacheForever;
                await Results.File(copy, "image/webp", lastModified: original.LastModified).ExecuteAsync(context);
                return;
            }

            await next();
        });
        MapFolder(app, physicalPath, requestPath);
    }

    private const string CacheForever = "public,max-age=31536000,immutable";
    private const string CacheForADay = "public,max-age=86400";

    private static void MapFolder(IApplicationBuilder app, string physicalPath, string requestPath)
    {
        if (!Directory.Exists(physicalPath))
            return;

        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(physicalPath),
            RequestPath = requestPath,
            // The full picture in place of a smaller copy: perhaps the copy was not ready yet, so ask again.
            OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl =
                ctx.Context.Request.Query.ContainsKey("w") ? CacheForADay : CacheForever
        });
    }
}
