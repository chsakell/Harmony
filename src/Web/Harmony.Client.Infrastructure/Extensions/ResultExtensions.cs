using Harmony.Shared.Wrapper;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Harmony.Client.Infrastructure.Extensions
{
    internal static class ResultExtensions
    {
        /// <summary>
        /// The message of a failed result made from a non-2xx response that carries no result envelope (spec #27,
        /// FR-251), for example an empty 401 or 405, or an error page from a proxy.
        /// </summary>
        internal const string GenericErrorMessage = "The request could not be completed. Please try again.";

        private static readonly JsonSerializerOptions EnvelopeOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            ReferenceHandler = ReferenceHandler.Preserve
        };

        private static readonly JsonSerializerOptions PaginatedOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        internal static async Task<IResult<T>> ToResult<T>(this HttpResponseMessage response) =>
            await ReadAsync<Result<T>>(response, EnvelopeOptions, () => Result<T>.Fail(GenericErrorMessage));

        internal static async Task<IResult> ToResult(this HttpResponseMessage response) =>
            await ReadAsync<Result>(response, EnvelopeOptions, () => (Result)Result.Fail(GenericErrorMessage));

        internal static async Task<PaginatedResult<T>> ToPaginatedResult<T>(this HttpResponseMessage response) =>
            await ReadAsync(response, PaginatedOptions, () => PaginatedResult<T>.Failure([GenericErrorMessage]));

        /// <summary>
        /// Reads the result envelope. A 2xx response is read as before. A non-2xx response whose body is empty or is not
        /// an envelope becomes <paramref name="failed"/>, so the page gets a failed result instead of an exception.
        /// </summary>
        private static async Task<TResult> ReadAsync<TResult>(HttpResponseMessage response, JsonSerializerOptions options, Func<TResult> failed)
            where TResult : class
        {
            var responseAsString = await response.Content.ReadAsStringAsync();

            if (response.IsSuccessStatusCode)
            {
                return JsonSerializer.Deserialize<TResult>(responseAsString, options);
            }

            if (!IsEnvelope(responseAsString))
            {
                return failed();
            }

            try
            {
                return JsonSerializer.Deserialize<TResult>(responseAsString, options) ?? failed();
            }
            catch (JsonException)
            {
                return failed();
            }
        }

        /// <summary>A JSON object with a <c>succeeded</c> property, in any case.</summary>
        private static bool IsEnvelope(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
            {
                return false;
            }

            try
            {
                using var document = JsonDocument.Parse(body);
                return document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.EnumerateObject().Any(property => string.Equals(property.Name, "succeeded", StringComparison.OrdinalIgnoreCase));
            }
            catch (JsonException)
            {
                return false;
            }
        }
    }
}
