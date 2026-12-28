using System;

namespace FocusUp.Infrastructure.Repositories
{
    public abstract class BaseRepository<T> : IRepository<T>
    {
        protected readonly DatabaseConnection _dbConnection;
        private readonly RepositoryTable _table;

        // Closed set of repository tables. Identifiers cannot come from requests.
        protected enum RepositoryTable
        {
            Badge, Category, PasswordResetToken, Task, TaskLog, User, UserBadge,
            UserRefreshToken, UserStats, XpEvent
        }

        protected BaseRepository(DatabaseConnection dbConnection, RepositoryTable table)
        {
            _dbConnection = dbConnection;
            _table = table;
        }

        public virtual T? GetById(int id)
        {
            throw new NotImplementedException();
        }

        public virtual int Insert(T entity)
        {
            throw new NotImplementedException();
        }
        public virtual void Update(T entity)
        {
            throw new NotImplementedException();
        }
        public virtual void Delete(int id)
        {
            var connection = _dbConnection.GetConnection();
            using var cmd = connection.CreateCommand();

            // Each statement is fixed, and the ID is always bound separately.
            switch (_table)
            {
                case RepositoryTable.Badge:
                    cmd.CommandText = "DELETE FROM Badge WHERE id = @id";
                    break;
                case RepositoryTable.Category:
                    cmd.CommandText = "DELETE FROM Category WHERE id = @id";
                    break;
                case RepositoryTable.PasswordResetToken:
                    cmd.CommandText = "DELETE FROM PasswordResetToken WHERE id = @id";
                    break;
                case RepositoryTable.Task:
                    cmd.CommandText = "DELETE FROM Task WHERE id = @id";
                    break;
                case RepositoryTable.TaskLog:
                    cmd.CommandText = "DELETE FROM TaskLog WHERE id = @id";
                    break;
                case RepositoryTable.User:
                    cmd.CommandText = "DELETE FROM User WHERE id = @id";
                    break;
                case RepositoryTable.UserBadge:
                    cmd.CommandText = "DELETE FROM UserBadge WHERE id = @id";
                    break;
                case RepositoryTable.UserRefreshToken:
                    cmd.CommandText = "DELETE FROM UserRefreshToken WHERE id = @id";
                    break;
                case RepositoryTable.UserStats:
                    cmd.CommandText = "DELETE FROM UserStats WHERE id = @id";
                    break;
                case RepositoryTable.XpEvent:
                    cmd.CommandText = "DELETE FROM XpEvent WHERE id = @id";
                    break;
                default:
                    throw new InvalidOperationException("Unsupported repository table.");
            }
            cmd.Parameters.AddWithValue("@id", id);

            cmd.ExecuteNonQuery();
        }
    }
}
