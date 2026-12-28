using FastEndpoints;
using FluentValidation.Results;
using IdealWeightNutrition.Application.Validation;

namespace IdealWeightNutrition.Api.Http;

/// <summary>How all endpoints run: their address, the request checks and the error answers.</summary>
public static class ApiEndpoints
{
    public const string Unreadable = "The request could not be read. Check the values and try again.";

    public static void AddApiEndpoints(this IServiceCollection services) =>
        services.AddFastEndpoints(options =>
        {
            options.DisableAutoDiscovery = true;
            options.Assemblies = [typeof(ApiEndpoints).Assembly, typeof(EmailText).Assembly];
            // The checks in the Application project are plain FluentValidation classes. Without this none of them runs.
            options.IncludeAbstractValidators = true;
        });

    public static void UseApiEndpoints(this IApplicationBuilder app) =>
        app.UseFastEndpoints(config =>
        {
            config.Endpoints.RoutePrefix = "api";
            config.Errors.ResponseBuilder = (failures, _, statusCode) => ApiError.Of(statusCode, failures);
            config.Errors.ProducesMetadataType = typeof(ApiError);
            // The texts of .NET name classes and byte positions. "$.price" is the field "price".
            config.Binding.JsonExceptionTransformer = error =>
                error.Path is { Length: > 2 } path ? Unusable(path[2..]) : new ValidationFailure(null, Unreadable);
            config.Binding.FailureMessage = (_, field, _) => Unusable(field).ErrorMessage;
        });

    private static ValidationFailure Unusable(string field) => new(field, $"Check the value of '{field}'.");
}
