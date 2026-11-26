using Microsoft.Data.SqlClient;

namespace Acoes_Fiis.Data
{
    /// <summary>Lê a seção "Banco" do banco.json e resolve qual connection string usar.</summary>
    public class ConfiguracaoBanco
    {
        public string Modo { get; }
        public string ConnectionString { get; }

        public bool EhAzure => Modo == "Azure";

        // BACKUP DATABASE ... TO DISK só existe no SQL Server local; o Azure SQL faz backup sozinho.
        public bool BackupLocalHabilitado => !EhAzure;

        private ConfiguracaoBanco(string modo, string connectionString)
        {
            Modo = modo;
            ConnectionString = connectionString;
        }

        public static ConfiguracaoBanco Carregar(IConfiguration configuration)
        {
            var secao = configuration.GetSection("Banco");
            string? modoLido = secao["Modo"]?.Trim();

            string modo = string.Equals(modoLido, "Local", StringComparison.OrdinalIgnoreCase) ? "Local"
                        : string.Equals(modoLido, "Azure", StringComparison.OrdinalIgnoreCase) ? "Azure"
                        : throw new InvalidOperationException("banco.json: \"Banco:Modo\" deve ser \"Local\" ou \"Azure\".");

            string? connectionString = secao[$"{modo}:ConnectionString"];
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException($"banco.json: \"Banco:{modo}:ConnectionString\" não informada.");

            if (modo == "Azure")
            {
                var builder = new SqlConnectionStringBuilder(connectionString);

                string? senha = secao["Azure:Senha"];
                if (!string.IsNullOrEmpty(senha)) builder.Password = senha;

                if (builder.DataSource.Contains("SEU-SERVIDOR", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("banco.json: preencha o servidor em \"Banco:Azure:ConnectionString\".");

                if (string.IsNullOrEmpty(builder.Password))
                    throw new InvalidOperationException("Senha do Azure SQL não informada. Use: dotnet user-secrets set \"Banco:Azure:Senha\" \"...\" ou a variável Banco__Azure__Senha.");

                connectionString = builder.ConnectionString;
            }

            return new ConfiguracaoBanco(modo, connectionString);
        }
    }
}
