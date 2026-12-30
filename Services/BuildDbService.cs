using Microsoft.EntityFrameworkCore;
using Models.DTOs;
using Repos;
using Repos.Interfaces;

namespace Services
{
    public class BuildDbService(IDbContextFactory<BookshelfDbContext> DbCtx, ITokenRepo tokenRepo) : IBuildDbService
    {
        public async Task Init()
        {
            using var context = DbCtx.CreateDbContext();
            context.Database.EnsureCreated();

            VersionDbTables? actualVesionDbTables = context.VersionDbTables.FirstOrDefault();

            VersionDbTables newVersionDbTables = new() { Id = 0, VERSION = 21 };

            if (actualVesionDbTables != null)
            {
                if (actualVesionDbTables.VERSION != newVersionDbTables.VERSION)
                {
                    context.Database.EnsureDeleted();
                    context.Database.EnsureCreated();

                    actualVesionDbTables.VERSION = newVersionDbTables.VERSION;

                    context.VersionDbTables.Add(actualVesionDbTables);

                    context.SaveChanges();
                }
            }
            else
            {
                context.VersionDbTables.Add(newVersionDbTables);

                context.SaveChanges();
            }

            await tokenRepo.MoveFromDatabaseAsync();
        }

        public async Task CleanLocalDatabase()
        {
            using var context = DbCtx.CreateDbContext();

            context.Book.RemoveRange(context.Book);
            context.User.RemoveRange(context.User);
            context.BookHistoric.RemoveRange(context.BookHistoric);
            context.BookHistoricItem.RemoveRange(context.BookHistoricItem);
            context.ApiOperationQueue.RemoveRange(context.ApiOperationQueue);
            context.SyncCursor.RemoveRange(context.SyncCursor);

            await context.SaveChangesAsync();

            await tokenRepo.ClearAsync();
        }
    }
}
