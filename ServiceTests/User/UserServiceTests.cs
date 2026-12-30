using ApiRepo.Interfaces;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Models.Responses;
using Moq;
using Repos.Interfaces;
using Services;
using Services.User;
using System.Text.Json;

namespace ServiceTests.User
{
    [TestClass()]
    public class UserServiceTests
    {

        readonly Mock<IUserApiRepo> UserApiRepo = new();
        readonly Mock<IUserRepo> userRepo = new();
        readonly Mock<IBuildDbService> BuildDbService = new();

        [TestMethod()]
        public async Task SignIn_Success_Test()
        {
            string email = "emanuel_teste@email.com";
            string password = "121212";

            string tokenContent = JsonSerializer.Serialize(new { token = "test", refreshToken = "refresh_test" });
            ApiResp tokenResponse = new() { Success = true, Content = tokenContent };

            ApiResp apiResponse = new() { Content = "{\"id\":1,\"name\":\"Emanuel Martins\",\"email\":\"emanuel.teste@email.com\",\"createdAt\":\"2023-08-12T12:43:22.24644\"}", Success = true };
            Models.DTOs.UserDTO? actualUser = null;


            UserApiRepo.Setup(x => x.GetTokenAsync(email, password)).ReturnsAsync(tokenResponse);
            UserApiRepo.Setup(x => x.GetUserAsync("test")).ReturnsAsync(apiResponse);
            userRepo.Setup(x => x.GetUserLocalAsync()).ReturnsAsync(actualUser);
            userRepo.Setup(x => x.CreateAsync(It.IsAny<Models.DTOs.UserDTO?>())).ReturnsAsync(1);

            UserService userService = new(UserApiRepo.Object, userRepo.Object, BuildDbService.Object);

            var respSignIn = await userService.SignIn(email, password);

            if (respSignIn != null && respSignIn.Success)
            {
                Assert.AreEqual(respSignIn.Content, 1);
            }
            else
                Assert.Fail();
        }

        [TestMethod()]
        public async Task SignIn_WrongCredentials_Test()
        {
            string email = "emanuel_teste@email.com";
            string password = "111212";

            ApiResp tokenResponse = new() { Success = false, Content = "User/Password incorrect", ErrorCode = ErrorCodeTypes.InvalidUserPasswordLogin };

            UserApiRepo.Setup(x => x.GetTokenAsync(email, password)).ReturnsAsync(tokenResponse);

            UserService userService = new(UserApiRepo.Object, userRepo.Object, BuildDbService.Object);

            var respSignIn = await userService.SignIn(email, password);

            if (respSignIn != null && !respSignIn.Success)
            {
                Assert.AreEqual(ErrorCodeTypes.InvalidUserPasswordLogin, respSignIn.ErrorCode);
            }
            else
                Assert.Fail();
        }

        [TestMethod()]
        public async Task ReSignIn_Sucess_Test()
        {
            string email = "emanuel_teste@email.com";
            string password = "121212";

            string tokenContent = JsonSerializer.Serialize(new { token = "test", refreshToken = "refresh_test" });
            ApiResp tokenResponse = new() { Success = true, Content = tokenContent };

            ApiResp apiResponse = new() { Content = "{\"id\":1,\"name\":\"Emanuel Martins\",\"email\":\"emanuel.teste@email.com\",\"createdAt\":\"2023-08-12T12:43:22.24644\"}", Success = true };
#pragma warning disable CS0612
            Models.DTOs.UserDTO? actualUser = new() { Id = 1, Email = "emanuel.teste@email.com", LastUpdate = DateTime.Now, Name = "Emanuel Martins", Token = "test", RefreshToken = "old_refresh" };
#pragma warning restore CS0612


            UserApiRepo.Setup(x => x.GetTokenAsync(email, password)).ReturnsAsync(tokenResponse);
            UserApiRepo.Setup(x => x.GetUserAsync("test")).ReturnsAsync(apiResponse);
            userRepo.Setup(x => x.GetUserLocalAsync()).ReturnsAsync(actualUser);
            userRepo.Setup(x => x.UpdateAsync(It.IsAny<Models.DTOs.UserDTO>()));

            UserService userService = new(UserApiRepo.Object, userRepo.Object, BuildDbService.Object);

            var respSignIn = await userService.SignIn(email, password);

            if (respSignIn != null && respSignIn.Success)
            {
                Assert.AreEqual(respSignIn.Content, 1);
                userRepo.Verify(x => x.UpdateAsync(It.IsAny<Models.DTOs.UserDTO>()), Times.Exactly(1));
            }
            else
                Assert.Fail();
        }

        [TestMethod()]
        public async Task ReSignIn_AnotherUser_Test()
        {
            string email = "emanuel_teste@email.com";
            string password = "121212";

            string tokenContent = JsonSerializer.Serialize(new { token = "test", refreshToken = "refresh_test" });
            ApiResp tokenResponse = new() { Success = true, Content = tokenContent };

            ApiResp apiResponse = new() { Content = "{\"id\":1,\"name\":\"Emanuel Martins\",\"email\":\"emanuel.teste@email.com\",\"createdAt\":\"2023-08-12T12:43:22.24644\"}", Success = true };
#pragma warning disable CS0612
            Models.DTOs.UserDTO? actualUser = new() { Id = 2, Email = "emanuel.teste@email.com", LastUpdate = DateTime.Now, Name = "Emanuel Martins", Token = "test", RefreshToken = "old_refresh" };
#pragma warning restore CS0612

            UserApiRepo.Setup(x => x.GetTokenAsync(email, password)).ReturnsAsync(tokenResponse);
            UserApiRepo.Setup(x => x.GetUserAsync("test")).ReturnsAsync(apiResponse);
            userRepo.Setup(x => x.GetUserLocalAsync()).ReturnsAsync(actualUser);
            userRepo.Setup(x => x.CreateAsync(It.IsAny<Models.DTOs.UserDTO?>())).ReturnsAsync(1);

            UserService userService = new(UserApiRepo.Object, userRepo.Object, BuildDbService.Object);

            var respSignIn = await userService.SignIn(email, password);

            if (respSignIn != null && respSignIn.Success)
            {
                Assert.AreEqual(respSignIn.Content, 1);
                BuildDbService.Verify(x => x.CleanLocalDatabase(), Times.Exactly(1));
                userRepo.Verify(x => x.CreateAsync(It.IsAny<Models.DTOs.UserDTO?>()), Times.Exactly(1));
            }
            else
                Assert.Fail();
        }

        [TestMethod()]
        [DataRow(true)]
        [DataRow(false)]
        public async Task SignIn_OtherAccount_AsksBeforeCleaning_Test(bool confirmed)
        {
            UserApiRepo.Setup(x => x.GetTokenAsync("a@a.com", "1234")).ReturnsAsync(new ApiResp { Success = true, Content = "{\"token\":\"test\"}" });
            UserApiRepo.Setup(x => x.GetUserAsync("test")).ReturnsAsync(new ApiResp { Success = true, Content = "{\"id\":2}" });
            userRepo.Setup(x => x.GetUserLocalAsync()).ReturnsAsync(new Models.DTOs.UserDTO { Id = 1 });

            int? askedUid = null;
            ServiceResponse resp = await new UserService(UserApiRepo.Object, userRepo.Object, BuildDbService.Object)
                .SignIn("a@a.com", "1234", uid => { askedUid = uid; return Task.FromResult(confirmed); });

            Assert.AreEqual(1, askedUid);
            Assert.AreEqual(confirmed, resp.Success);
            BuildDbService.Verify(x => x.CleanLocalDatabase(), confirmed ? Times.Once() : Times.Never());
        }
    }
}
