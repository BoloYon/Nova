using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Nova.Data
{
    public static class DatabaseBackup
    {
        public static void Create(string databasePath, string backupPath)
        {
            CheckSeparateFiles(databasePath, backupPath);

            string temporaryPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(backupPath))!, Path.GetRandomFileName());

            try
            {
                using (SqliteConnection source = Open(databasePath, SqliteOpenMode.ReadOnly))
                using (SqliteConnection destination = Open(temporaryPath, SqliteOpenMode.ReadWriteCreate))
                {
                    source.BackupDatabase(destination);
                    CheckIntegrity(destination);
                }

                File.Move(temporaryPath, backupPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }

        public static string Restore(string databasePath, string backupPath)
        {
            CheckSeparateFiles(databasePath, backupPath);

            using SqliteConnection source = Open(backupPath, SqliteOpenMode.ReadOnly);
            CheckIntegrity(source);

            //Reject backups whose schema does not match this installation
            using (SqliteConnection current = Open(databasePath, SqliteOpenMode.ReadOnly))
            {
                List<string> currentMigrations = ReadMigrations(current);
                if (currentMigrations.Count == 0 || !currentMigrations.SequenceEqual(ReadMigrations(source)) ||
                    !ReadSchema(current).SequenceEqual(ReadSchema(source)))
                {
                    throw new InvalidDataException("Choose a Nova backup from the same database version.");
                }
            }

            string backupFolder = Path.Combine(Path.GetDirectoryName(databasePath)!, "Backups");
            Directory.CreateDirectory(backupFolder);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string recoveryPath = Path.Combine(backupFolder, $"before-restore-{stamp}-{Guid.NewGuid():N}.db");
            Create(databasePath, recoveryPath);

            //SQLite replaces the destination in a single backup transaction
            try
            {
                using SqliteConnection destination = Open(databasePath, SqliteOpenMode.ReadWrite);
                source.BackupDatabase(destination);
            }
            catch (SqliteException ex)
            {
                throw new IOException($"Restore could not finish. Recovery backup: {recoveryPath}", ex);
            }

            return recoveryPath;
        }

        private static List<string> ReadMigrations(SqliteConnection connection)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId
                """;

            using SqliteDataReader reader = command.ExecuteReader();
            List<string> migrations = new List<string>();
            while (reader.Read())
            {
                migrations.Add(reader.GetString(0));
            }

            return migrations;
        }

        private static List<string> ReadSchema(SqliteConnection connection)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = """
                SELECT name || ':' || sql FROM sqlite_schema
                WHERE type = 'table' AND name NOT LIKE 'sqlite_%'
                ORDER BY name
                """;

            using SqliteDataReader reader = command.ExecuteReader();
            List<string> schema = new List<string>();
            while (reader.Read())
            {
                schema.Add(reader.GetString(0));
            }

            return schema;
        }

        private static void CheckIntegrity(SqliteConnection connection)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "PRAGMA integrity_check";

            if (!string.Equals(command.ExecuteScalar() as string, "ok", StringComparison.Ordinal))
            {
                throw new InvalidDataException("The database failed its integrity check.");
            }
        }

        private static SqliteConnection Open(string path, SqliteOpenMode mode)
        {
            SqliteConnectionStringBuilder settings = new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = mode,
                Pooling = false
            };

            SqliteConnection connection = new SqliteConnection(settings.ToString());

            try
            {
                connection.Open();
                return connection;
            }
            catch
            {
                connection.Dispose();
                throw;
            }
        }

        private static void CheckSeparateFiles(string databasePath, string backupPath)
        {
            if (string.Equals(Path.GetFullPath(databasePath), Path.GetFullPath(backupPath), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Choose a file other than Nova’s active database.");
            }
        }
    }
}
