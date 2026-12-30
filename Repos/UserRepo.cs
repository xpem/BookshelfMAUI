using Microsoft.EntityFrameworkCore;
using Models;
using Models.DTOs;
using Microsoft.EntityFrameworkCore.Internal;
using Repos.Interfaces;

namespace Repos
{
    public class UserRepo(IDbContextFactory<BookshelfDbContext> bookshelfDbContext, ITokenRepo tokenRepo) : IUserRepo
    {
        public async Task<UserDTO?> GetUserLocalAsync()
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return await context.User.FirstOrDefaultAsync();
        }

        //public Task<int> GetUidAsync() => bookshelfDbContext.User.Select(x => x.Id).FirstAsync();

        public async Task<int> CreateAsync(UserDTO user)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            await context.User.AddAsync(new UserDTO { Id = user.Id, Name = user.Name, Email = user.Email, LastUpdate = user.LastUpdate });
            int created = await context.SaveChangesAsync();

            await tokenRepo.SaveAsync(new AuthTokens(user.Id, user.Token, user.RefreshToken));

            return created;
        }

        public async Task UpdateAsync(UserDTO user)
        {
            using var context = bookshelfDbContext.CreateDbContext();

            await context.User.Where(x => x.Id == user.Id).ExecuteUpdateAsync(y => y
            .SetProperty(z => z.Email, user.Email)
            .SetProperty(z => z.Name, user.Name));

            await tokenRepo.SaveAsync(new AuthTokens(user.Id, user.Token, user.RefreshToken));
        }

        public int UpdateLastUpdate(DateTime lastUpdate, int uid)
        {
            using var context = bookshelfDbContext.CreateDbContext();
            return context.User.Where(x => x.Id == uid).ExecuteUpdate(y => y.SetProperty(z => z.LastUpdate, lastUpdate));
        }

    }
}
