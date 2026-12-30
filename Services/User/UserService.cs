using ApiRepo.Interfaces;
using Models.Responses;
using Repos.Interfaces;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Services.User
{
    public class UserService(IUserApiRepo UserApiRepo, IUserRepo userRepo, IBuildDbService BuildDbService) : IUserService
    {
        public async Task<ServiceResponse> AddUser(string name, string email, string password)
        {
            ApiResp resp = await UserApiRepo.AddUserAsync(name.Trim(), NormalizeEmail(email), password);

            if (!resp.Success)
                return new ServiceResponse() { Success = false, ErrorCode = resp.ErrorCode };

            return ParseObject(resp.Content)?["id"]?.GetValue<int>() is > 0
                ? new ServiceResponse() { Success = true }
                : new ServiceResponse() { Success = false, ErrorCode = ErrorCodeTypes.Unknown };
        }

        public async Task<ServiceResponse> RecoverPassword(string email)
        {
            ApiResp resp = await UserApiRepo.RecoverPasswordAsync(NormalizeEmail(email));

            return resp.Success
                ? new ServiceResponse() { Success = true }
                : new ServiceResponse() { Success = false, ErrorCode = resp.ErrorCode };
        }

        /// <summary>
        /// Phone keyboards usually add a space after a suggested email.
        /// </summary>
        private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

        /// <summary>
        /// Null when the content is not a json object, as in an error page.
        /// </summary>
        private static JsonObject? ParseObject(string? content)
        {
            if (string.IsNullOrWhiteSpace(content))
                return null;

            try { return JsonNode.Parse(content) as JsonObject; }
            catch (JsonException) { return null; }
        }

        public Task<Models.DTOs.UserDTO?> GetAsync() => userRepo.GetUserLocalAsync();

        public async Task<ServiceResponse> SignIn(string email, string password, Func<int, Task<bool>>? confirmAccountSwitch = null)
        {
            ApiResp tokenResp = await UserApiRepo.GetTokenAsync(NormalizeEmail(email), password);

            if (!tokenResp.Success)
                return new ServiceResponse() { Success = false, ErrorCode = tokenResp.ErrorCode };

            JsonObject? tokenJson = ParseObject(tokenResp.Content);
            string? userToken = tokenJson?["token"]?.GetValue<string>();

            if (userToken is null)
                return new ServiceResponse() { Success = false, ErrorCode = ErrorCodeTypes.Unknown };

            ApiResp resp = await UserApiRepo.GetUserAsync(userToken);

            if (!resp.Success)
            {
                bool unavailable = resp.ErrorCode == ErrorCodeTypes.ServerUnavaliable || resp.StatusCode >= 500;
                return new ServiceResponse() { Success = false, ErrorCode = unavailable ? ErrorCodeTypes.ServerUnavaliable : ErrorCodeTypes.Unknown };
            }

            JsonObject? userResponse = ParseObject(resp.Content);
            int id = userResponse?["id"]?.GetValue<int>() ?? 0;

            // Without an id, the local data would belong to nobody
            if (userResponse is null || id == 0)
                return new ServiceResponse() { Success = false, ErrorCode = ErrorCodeTypes.Unknown };

            Models.DTOs.UserDTO user = new()
            {
                Id = id,
                Name = userResponse["name"]?.GetValue<string>(),
                Email = userResponse["email"]?.GetValue<string>(),
                Token = userToken,
                RefreshToken = tokenJson?["refreshToken"]?.GetValue<string>()
            };

            Models.DTOs.UserDTO? actualUser = await userRepo.GetUserLocalAsync();

            if (actualUser is not null && actualUser.Id == user.Id)
                await userRepo.UpdateAsync(user);
            else
            {
                if (actualUser is not null)
                {
                    if (confirmAccountSwitch is not null && !await confirmAccountSwitch(actualUser.Id))
                        return new ServiceResponse() { Success = false, ErrorCode = ErrorCodeTypes.Canceled };

                    await BuildDbService.CleanLocalDatabase();
                }

                await userRepo.CreateAsync(user);
            }

            return new ServiceResponse() { Success = true, Content = user.Id };
        }

        public void UpdateLocalUserLastUpdate(int uid)
        {
            userRepo.UpdateLastUpdate(DateTime.Now, uid);
        }
    }
}
