using ApiRepo;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Models.DTOs;
using Models.Responses;
using Moq;
using Repos.Interfaces;
using Services;
using Services.User;

namespace ServiceTests.User
{
    /// <summary>
    /// What the user is told for each answer of the API, passing through the real UserApiRepo.
    /// </summary>
    [TestClass]
    public class UserApiAnswersTests
    {
        private sealed class FakeUserApi(params ApiResp[] answers) : UserApiRepo
        {
            private int next;

            public string? LastJson;

            protected override Task<ApiResp> SendAsync(RequestsTypes requestsType, string url, string? userToken = null, string? jsonContent = null)
            {
                LastJson = jsonContent;
                return Task.FromResult(answers[next++]);
            }
        }

        private readonly Mock<IUserRepo> userRepo = new();

        private UserService Service(UserApiRepo api) => new(api, userRepo.Object, new Mock<IBuildDbService>().Object);

        private static ApiResp Answer(int status, string content) => new() { Success = status < 400, StatusCode = status, Content = content, ErrorCode = ErrorCodeTypes.Unknown };

        [TestMethod]
        [DataRow(401, "{\"error\":\"User/Password incorrect\"}", ErrorCodeTypes.InvalidUserPasswordLogin)]
        [DataRow(400, "User/Password incorrect", ErrorCodeTypes.InvalidUserPasswordLogin)]
        [DataRow(401, "\"text\"", ErrorCodeTypes.InvalidUserPasswordLogin)]
        [DataRow(502, "<html></html>", ErrorCodeTypes.ServerUnavaliable)]
        [DataRow(429, "", ErrorCodeTypes.Unknown)]
        [DataRow(200, "<html></html>", ErrorCodeTypes.Unknown)]
        public async Task SignIn_Failures(int status, string content, ErrorCodeTypes expected)
        {
            ServiceResponse resp = await Service(new FakeUserApi(Answer(status, content))).SignIn("a@a.com", "1234");

            Assert.IsFalse(resp.Success);
            Assert.AreEqual(expected, resp.ErrorCode);
        }

        [TestMethod]
        public async Task SignIn_WithoutConnection()
        {
            ApiResp offline = new() { Success = false, Content = null, ErrorCode = ErrorCodeTypes.ServerUnavaliable };

            Assert.AreEqual(ErrorCodeTypes.ServerUnavaliable, (await Service(new FakeUserApi(offline)).SignIn("a@a.com", "1234")).ErrorCode);
        }

        [TestMethod]
        [DataRow(200, "{\"name\":\"Ana\"}", ErrorCodeTypes.Unknown)]
        [DataRow(503, "", ErrorCodeTypes.ServerUnavaliable)]
        public async Task SignIn_WithoutUserData_StoresNothing(int status, string content, ErrorCodeTypes expected)
        {
            FakeUserApi api = new(Answer(200, "{\"token\":\"t\"}"), Answer(status, content));

            Assert.AreEqual(expected, (await Service(api).SignIn("a@a.com", "1234")).ErrorCode);
            userRepo.Verify(x => x.CreateAsync(It.IsAny<UserDTO>()), Times.Never());
        }

        [TestMethod]
        [DataRow(409, "", ErrorCodeTypes.ExistingObject)]
        [DataRow(400, "{\"error\":\"invalid\"}", ErrorCodeTypes.InvalidObject)]
        [DataRow(500, "<html></html>", ErrorCodeTypes.ServerUnavaliable)]
        [DataRow(200, "<html></html>", ErrorCodeTypes.Unknown)]
        public async Task AddUser_Failures(int status, string content, ErrorCodeTypes expected)
        {
            ServiceResponse resp = await Service(new FakeUserApi(Answer(status, content))).AddUser("Ana", "a@a.com", "1234");

            Assert.IsFalse(resp.Success);
            Assert.AreEqual(expected, resp.ErrorCode);
        }

        [TestMethod]
        public async Task AddUser_IgnoresSpacesAroundNameAndEmail()
        {
            FakeUserApi api = new(Answer(201, "{\"id\":1}"));

            Assert.IsTrue((await Service(api).AddUser(" Ana ", " A@a.com ", " 1234 ")).Success);

            // The password is sent as typed
            Assert.AreEqual("{\"name\":\"Ana\",\"email\":\"a@a.com\",\"password\":\" 1234 \"}", api.LastJson);
        }

        [TestMethod]
        [DataRow(200, true)]
        [DataRow(404, false)]
        [DataRow(500, false)]
        public async Task RecoverPassword_TellsIfItWasSent(int status, bool sent)
            => Assert.AreEqual(sent, (await Service(new FakeUserApi(Answer(status, ""))).RecoverPassword("a@a.com")).Success);
    }
}
