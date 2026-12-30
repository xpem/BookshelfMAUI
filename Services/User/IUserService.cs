using Models.Responses;

namespace Services.User
{
    public interface IUserService
    {
        Task<ServiceResponse> AddUser(string name, string email, string password);

        Task<ServiceResponse> RecoverPassword(string email);

        Task<Models.DTOs.UserDTO?> GetAsync();

        /// <param name="confirmAccountSwitch">Called with the id of the account stored in the device before its data
        /// is deleted to sign in with another one. Returning false cancels the sign in.</param>
        Task<ServiceResponse> SignIn(string email, string password, Func<int, Task<bool>>? confirmAccountSwitch = null);

        void UpdateLocalUserLastUpdate(int uid);
    }
}
