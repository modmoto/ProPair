using Microsoft.Extensions.DependencyInjection;
using ProPair.Application.Ports;
using ProPair.Application.UseCases;
using QuestPDF.Infrastructure;

namespace ProPair.Adapters.Pdf;

public static class DependencyInjection
{
    /// <summary>The PDF export and its renderer. Only the app needs it, not the sync process.</summary>
    public static IServiceCollection AddPdfExport(this IServiceCollection services)
    {
        PreparationPdfRenderer.Configure();
        services.AddSingleton<IPreparationPdfRenderer, PreparationPdfRenderer>();
        services.AddScoped<ExportPreparationPdf>();
        return services;
    }
}
