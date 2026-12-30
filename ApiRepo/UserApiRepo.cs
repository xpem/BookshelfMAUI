using ApiRepo.Interfaces;
using Models.Responses;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ApiRepo
{
    public class UserApiRepo : IUserApiRepo
    {
        private const string UserEndpoint = "/user";
        private const string SessionEndpoint = "/user/session";
        private const string RefreshSessionEndpoint = "/user/session/refresh";
        private const string RefreshTokenProperty = "refreshToken";
        private const string TokenProperty = "token";
        private const string ErrorProperty = "error";
        private const string ErrorsProperty = "errors";

        /// <summary>
        /// Sends the request. Replaced in the tests.
        /// </summary>
        protected virtual Task<ApiResp> SendAsync(RequestsTypes requestsType, string url, string? userToken = null, string? jsonContent = null)
            => HttpClientFunctions.Request(requestsType, url, userToken, jsonContent);

        public async Task<ApiResp> AddUserAsync(string name, string email, string password)
        {
            string json = JsonSerializer.Serialize(new { name, email, password });

            ApiResp resp = await SendAsync(RequestsTypes.Post, ApiKeys.ApiAddress + UserEndpoint, jsonContent: json);

            return resp.Success ? resp : Failure(resp, resp.StatusCode switch
            {
                409 => ErrorCodeTypes.ExistingObject,
                400 or 422 => ErrorCodeTypes.InvalidObject,
                _ => ErrorCodeTypes.Unknown
            });
        }

        public async Task<ApiResp> RecoverPasswordAsync(string email)
        {
            string json = JsonSerializer.Serialize(new { email });

            ApiResp resp = await SendAsync(RequestsTypes.Post, ApiKeys.ApiAddress + "/user/recoverpassword", jsonContent: json);

            return resp.Success ? resp : Failure(resp, ErrorCodeTypes.Unknown);
        }

        public async Task<ApiResp> GetTokenAsync(string email, string password)
        {
            string json = JsonSerializer.Serialize(new { email, password });

            var resp = await SendAsync(RequestsTypes.Post, ApiKeys.ApiAddress + SessionEndpoint, jsonContent: json);

            if (!resp.Success)
            {
                return Failure(resp, resp.StatusCode is 400 or 401 or 403
                    ? ErrorCodeTypes.InvalidUserPasswordLogin
                    : ErrorCodeTypes.Unknown);
            }

            if (resp.Content is not null && TryParseJson(resp.Content, out JsonNode? jResp))
            {
                string? token = GetStringValue(jResp, TokenProperty);

                if (!string.IsNullOrWhiteSpace(token))
                {
                    string? refreshToken = GetStringValue(jResp, RefreshTokenProperty);
                    string content = JsonSerializer.Serialize(new { token, refreshToken });

                    return new ApiResp { Success = true, Content = content, StatusCode = resp.StatusCode };
                }
            }

            return Failure(resp, ErrorCodeTypes.Unknown);
        }

        /// <summary>
        /// A server without connection or with an internal error is unavailable, whatever the request was.
        /// </summary>
        private static ApiResp Failure(ApiResp resp, ErrorCodeTypes errorCode)
        {
            string? error = null;

            if (resp.Content is not null && TryParseJson(resp.Content, out JsonNode? jResp) && jResp is JsonObject)
                error = GetStringValue(jResp, ErrorsProperty) ?? GetStringValue(jResp, ErrorProperty);

            return new ApiResp
            {
                Success = false,
                Content = error ?? resp.Content,
                StatusCode = resp.StatusCode,
                ErrorCode = resp.ErrorCode == ErrorCodeTypes.ServerUnavaliable || resp.StatusCode >= 500
                    ? ErrorCodeTypes.ServerUnavaliable
                    : errorCode
            };
        }

        private static bool TryParseJson(string content, out JsonNode? node)
        {
            try
            {
                node = JsonNode.Parse(content);
                return node is not null;
            }
            catch (JsonException)
            {
                node = null;
                return false;
            }
        }

        private static string? GetStringValue(JsonNode? node, string propertyName)
        {
            JsonNode? value = node?[propertyName];

            return value switch
            {
                null => null,
                JsonValue jsonValue when jsonValue.TryGetValue<string>(out string? text) => text,
                _ => value.ToJsonString()
            };
        }

        public async Task<(bool success, string? newToken)> RefreshTokenAsync(string refreshToken)
        {
            string json = JsonSerializer.Serialize(new { refreshToken });

            var resp = await SendAsync(RequestsTypes.Post, ApiKeys.ApiAddress + RefreshSessionEndpoint, jsonContent: json);

            if (!resp.Success || string.IsNullOrWhiteSpace(resp.Content))
                return (false, null);

            JsonNode? jResp = JsonNode.Parse(resp.Content);
            string? newToken = jResp?["token"]?.GetValue<string>();

            if (string.IsNullOrWhiteSpace(newToken))
                return (false, null);

            return (true, resp.Content);
        }

        public async Task<ApiResp> GetUserAsync(string token)
        {
            return await SendAsync(RequestsTypes.Get, ApiKeys.ApiAddress + UserEndpoint, userToken: token);
        }
    }
}
