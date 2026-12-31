using System;
using System.Collections.Generic;

namespace Acoes_Fiis.DTOs.Pluggy
{
    public class PluggyStatusCarteiraDto
    {
        public bool TemCredenciais { get; set; }
        public bool TemCredenciaisGabriel { get; set; }
        public bool TemCredenciaisEla { get; set; }
        public bool ProntoParaVisao { get; set; }
        public int QuantidadeConexoesVisao { get; set; }
        public string ClientId { get; set; } = string.Empty;
        public string ClientIdEla { get; set; } = string.Empty;
        public string BaseUrl { get; set; } = "https://api.pluggy.ai";
        public string ItensGabrielTexto { get; set; } = string.Empty;
        public string ItensElaTexto { get; set; } = string.Empty;
        public string ItensCasalTexto { get; set; } = string.Empty;
        public DateTime? UltimaSincronizacao { get; set; }
        public bool AutoCarteiraAtiva { get; set; } = true;
        public int IntervaloDiasCarteira { get; set; } = 1;
        public DateTime? ProximaSincronizacaoCarteira =>
            UltimaSincronizacao.HasValue ? UltimaSincronizacao.Value.AddDays(IntervaloDiasCarteira) : null;
    }

    public class PluggyConexaoStatusDto
    {
        public string ItemId { get; set; } = string.Empty;
        public string Dono { get; set; } = "Gabriel";
        public string Instituicao { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime? UltimaAtualizacao { get; set; }
        public DateTime? ConsentimentoExpiraEm { get; set; }
        public bool AutorizacaoExpirada { get; set; }
        public bool Sucesso { get; set; }
        public string? Mensagem { get; set; }
    }

    public class PluggyAtivoPreviaDto
    {
        public string Ticker { get; set; } = string.Empty;
        public string Nome { get; set; } = string.Empty;
        public string TipoAtivo { get; set; } = "Acao"; // Acao | Fii | Geral | RendaFixa
        public string ClasseAtivo { get; set; } = "Ação"; // Ação | FII | ETF | BDR | Renda Fixa | Outros
        public string SubtipoPluggy { get; set; } = string.Empty;
        public string Dono { get; set; } = "Gabriel";
        public string Moeda { get; set; } = "BRL";
        public int QuantidadeAtual { get; set; }
        public int QuantidadePluggy { get; set; }
        public decimal PrecoMedioAtual { get; set; }
        public decimal PrecoMedioPluggy { get; set; }
        public bool TemPrecoMedioPluggy { get; set; }
        public decimal PrecoAtualPluggy { get; set; }
        public decimal SaldoPluggy { get; set; }
        public decimal? TaxaRentabilidadePluggy { get; set; }
        public string AcaoSugerida { get; set; } = "Novo"; // Novo | Atualizar | Igual
        public bool Selecionado { get; set; } = true;
    }

    public class PluggyPreviaRequestDto
    {
        public string Visao { get; set; } = "Gabriel";
        public bool IncluirAcoes { get; set; } = true;
        public bool IncluirFiis { get; set; } = true;
        public bool IncluirEtfsBdrs { get; set; } = true;
        public bool IncluirRendaFixa { get; set; } = false;
    }

    public class PluggyPreviaResultadoDto
    {
        public bool Sucesso { get; set; }
        public string? Mensagem { get; set; }
        public List<PluggyConexaoStatusDto> Conexoes { get; set; } = new();
        public List<PluggyAtivoPreviaDto> Ativos { get; set; } = new();
        public int TotalIgnorados { get; set; }
        public int Novos => Ativos.FindAll(a => a.AcaoSugerida == "Novo").Count;
        public int Atualizaveis => Ativos.FindAll(a => a.AcaoSugerida == "Atualizar").Count;
        public int Iguais => Ativos.FindAll(a => a.AcaoSugerida == "Igual").Count;
    }

    public class PluggySincronizarRequestDto
    {
        public string Visao { get; set; } = "Gabriel";
        public bool AtualizarPrecoMedioExistente { get; set; } = false;
        public bool RemoverAusentes { get; set; } = false;
        public bool IncluirAcoes { get; set; } = true;
        public bool IncluirFiis { get; set; } = true;
        public bool IncluirEtfsBdrs { get; set; } = true;
        public bool IncluirRendaFixa { get; set; } = false;
        public List<PluggyAtivoPreviaDto>? AtivosSelecionados { get; set; }
    }

    public class PluggySincronizarResultadoDto
    {
        public bool Sucesso { get; set; }
        public string Mensagem { get; set; } = string.Empty;
        public int Inseridos { get; set; }
        public int Atualizados { get; set; }
        public int Removidos { get; set; }
        public int CotacoesAtualizadas { get; set; }
    }

    public class PluggySalvarConfigRequestDto
    {
        public string? Visao { get; set; }
        public string? ClientId { get; set; }
        public string? ClientSecret { get; set; }
        public string? ClientIdEla { get; set; }
        public string? ClientSecretEla { get; set; }
        public string? BaseUrl { get; set; }
        public string? ItensGabriel { get; set; }
        public string? ItensEla { get; set; }
        public string? ItensCasal { get; set; }
    }
}
