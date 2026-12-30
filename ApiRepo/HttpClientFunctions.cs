using ApiRepo.Interfaces;
using Models;
using Models.Responses;
using Repos.Interfaces;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ApiRepo
{
    public class HttpClientFunctions(ITokenRepo tokenRepo) : HttpClient, IHttpClientFunctions
    {
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);

        /// <summary>
        /// Shared by all the instances: the refresh token may be valid for only one use.
        /// </summary>
        private static readonly SemaphoreSlim RefreshLock = new(1, 1);

        public async Task<bool> CheckServer()
        {
            try
            {
                HttpClient httpClient = new() { Timeout = RequestTimeout };

                HttpResponseMessage httpResponse = await httpClient.GetAsync(ApiKeys.ApiAddress + "/imalive");

                if (httpResponse != null && httpResponse.IsSuccessStatusCode && !string.IsNullOrEmpty(await httpResponse.Content.ReadAsStringAsync())) return true;

                return false;
            }
            catch (Exception ex) { throw ex; }
        }

        public static async Task<ApiResp> Request(RequestsTypes requestsType, string url, string? userToken = null, string? jsonContent = null)
        {
            try
            {
                HttpClient httpClient = new(new HttpClientHandler
                {
                    SslProtocols = System.Security.Authentication.SslProtocols.Tls12
                })
                {
                    Timeout = RequestTimeout
                };

                if (userToken is not null)
                    httpClient.DefaultRequestHeaders.Add("authorization", "bearer " + userToken);

                HttpResponseMessage httpResponse = new();

                switch (requestsType)
                {
                    case RequestsTypes.Get:
                        httpResponse = await httpClient.GetAsync(url);
                        break;
                    case RequestsTypes.Post:
                        if (jsonContent is not null)
                        {
                            StringContent bodyContent = new(jsonContent, Encoding.UTF8, "application/json");
                            httpResponse = await httpClient.PostAsync(url, bodyContent);
                        }
                        else return new ApiResp() { Success = false, Content = null, ErrorCode = ErrorCodeTypes.Unknown };
                        break;
                    case RequestsTypes.Put:
                        if (jsonContent is not null)
                        {
                            StringContent bodyContent = new(jsonContent, Encoding.UTF8, "application/json");
                            httpResponse = await httpClient.PutAsync(url, bodyContent);
                        }
                        else return new ApiResp() { Success = false, Content = null, ErrorCode = ErrorCodeTypes.Unknown };
                        break;
                    case RequestsTypes.Delete:
                        httpResponse = await httpClient.DeleteAsync(url);
                        break;
                }

                return new ApiResp()
                {
                    Success = httpResponse.IsSuccessStatusCode,
                    ErrorCode = httpResponse.StatusCode == HttpStatusCode.Unauthorized ? ErrorCodeTypes.Unauthorized : ErrorCodeTypes.Unknown,
                    StatusCode = (int)httpResponse.StatusCode,
                    TryRefreshToken = httpResponse.StatusCode == HttpStatusCode.Unauthorized,
                    Content = await httpResponse.Content.ReadAsStringAsync()
                };
            }
            catch (Exception ex)
            {
                if (ex.InnerException is not null && (ex.InnerException.Message == "Nenhuma conexão pôde ser feita porque a máquina de destino as recusou ativamente." || ex.InnerException.Message.Contains("Este host não é conhecido.")))
                    return new ApiResp() { Success = false, Content = null, ErrorCode = ErrorCodeTypes.ServerUnavaliable };

                throw ex;
            }
        }

        Task<ApiResp> IHttpClientFunctions.Request(RequestsTypes requestsType, string url, string? userToken, string? jsonContent)
            => Request(requestsType, url, userToken, jsonContent);

        /// <summary>
        /// Sends the request. Replaced in the tests.
        /// </summary>
        protected virtual Task<ApiResp> ExecuteRequestAsync(RequestsTypes requestsType, string url, string? userToken, string? jsonContent)
            => Request(requestsType, url, userToken, jsonContent);

        public async Task<ApiResp> AuthRequestAsync(RequestsTypes requestsType, string url, string? jsonContent = null)
        {
            string? userToken = (await tokenRepo.GetAsync())?.Token;

            // The system may lose the encrypted values: the user has to sign in again, as in an expired session
            if (userToken is null)
                return new ApiResp { Success = false, Content = "", StatusCode = 401, ErrorCode = ErrorCodeTypes.Unauthorized, TryRefreshToken = true };

            ApiResp resp = await ExecuteRequestAsync(requestsType, url, userToken, jsonContent);

            if (resp.TryRefreshToken)
            {
                string? newToken = await RefreshTokenAsync(userToken);

                // Refused by the server: the user has to sign in again
                if (newToken is null)
                    return resp;

                resp = await ExecuteRequestAsync(requestsType, url, newToken, jsonContent);
            }

            if (resp.ErrorCode == ErrorCodeTypes.ServerUnavaliable)
                throw new HttpRequestException("Server unavailable.");

            return resp;
        }

        /// <summary>
        /// Returns the new token, or null when the server refuses the refresh token.
        /// A temporary failure throws, so it is not mistaken for an expired session.
        /// </summary>
        private async Task<string?> RefreshTokenAsync(string expiredToken)
        {
            await RefreshLock.WaitAsync();

            try
            {
                AuthTokens? tokens = await tokenRepo.GetAsync();

                // Another request has already refreshed it while this one waited
                if (!string.IsNullOrWhiteSpace(tokens?.Token) && tokens.Token != expiredToken)
                    return tokens.Token;

                if (tokens is null || string.IsNullOrWhiteSpace(tokens.RefreshToken))
                    return null;

                string json = JsonSerializer.Serialize(new { refreshToken = tokens.RefreshToken });

                ApiResp resp = await ExecuteRequestAsync(RequestsTypes.Post, ApiKeys.ApiAddress + "/user/session/refresh", null, json);

                if (!resp.Success)
                {
                    if (resp.StatusCode is >= 400 and < 500 and not (404 or 408 or 429))
                        return null;

                    throw new HttpRequestException($"The token could not be refreshed now (status {resp.StatusCode}).");
                }

                JsonNode? jResp = string.IsNullOrWhiteSpace(resp.Content) ? null : JsonNode.Parse(resp.Content);
                string? newToken = jResp?["token"]?.GetValue<string>();

                if (string.IsNullOrWhiteSpace(newToken))
                    throw new HttpRequestException("The refresh answer has no token.");

                // Without a new refresh token, the current one is still valid
                string? newRefreshToken = jResp?["refreshToken"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(newRefreshToken))
                    newRefreshToken = tokens.RefreshToken;

                await tokenRepo.SaveAsync(tokens with { Token = newToken, RefreshToken = newRefreshToken });

                return newToken;
            }
            finally
            {
                RefreshLock.Release();
            }
        }
    }
}
