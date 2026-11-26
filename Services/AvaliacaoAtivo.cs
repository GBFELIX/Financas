namespace Acoes_Fiis.Services
{
    public record Avaliacao(string Rotulo, string Cor);

    /// <summary>
    /// Regra única de veredito (Compra / Manter / Venda) usada pela Carteira, pela tela de Ações e pela de FIIs.
    /// Qualquer ajuste de limite deve ser feito só aqui.
    /// </summary>
    public static class AvaliacaoAtivo
    {
        public static readonly Avaliacao SemDados = new("Sem dados", "secondary");

        // Limites usados também pelo Radar de Aportes
        public const decimal AcaoPLForte = 10m;
        public const decimal AcaoRoeForte = 12m;
        public const decimal AcaoPVPMaximo = 3m;
        public const decimal FiiPVPCompra = 1.00m;

        public static Avaliacao Acao(decimal preco, decimal lpa, decimal vpa, decimal roe)
        {
            // Sem preço/VPA o P/VP vira 0 e o ativo pareceria "baratíssimo": nesse caso não há o que avaliar
            if (preco <= 0 || vpa <= 0) return SemDados;

            // Prejuízo (LPA <= 0) ou ROE negativo: risco, nunca compra
            if (lpa <= 0 || roe < 0) return new("Venda / Risco", "danger");

            decimal pl = preco / lpa;
            decimal pvp = preco / vpa;

            if (pl > 20m || pvp > AcaoPVPMaximo) return new("Venda / Caro", "danger");
            if (pl < AcaoPLForte && roe > AcaoRoeForte) return new("Compra Forte", "success");
            if (pvp < 1.5m && pl < 15m) return new("Compra", "primary");
            return new("Aguardar / Neutro", "secondary");
        }

        public static Avaliacao Fii(decimal preco, decimal vpa)
        {
            if (preco <= 0 || vpa <= 0) return SemDados;

            decimal pvp = preco / vpa;
            if (pvp < 0.95m) return new("Compra Forte", "success");
            if (pvp < FiiPVPCompra) return new("Compra", "primary");
            if (pvp < 1.05m) return new("Manter", "secondary");
            if (pvp < 1.10m) return new("Aguardar / Caro", "warning");
            return new("Venda / Caro", "danger");
        }
    }
}
