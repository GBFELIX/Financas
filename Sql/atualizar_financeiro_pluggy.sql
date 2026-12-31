-- ============================================================================
-- Script SQL Server / Azure SQL - Vinculo de Transacoes do Meu Pluggy
-- Tabela: dbo.ControleFinanceiro
-- Seguro para rodar mais de uma vez (idempotente).
-- ============================================================================

IF COL_LENGTH(N'dbo.ControleFinanceiro', N'PluggyTransactionId') IS NULL
BEGIN
    ALTER TABLE dbo.ControleFinanceiro
        ADD PluggyTransactionId NVARCHAR(100) NULL;
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'IX_ControleFinanceiro_PluggyTransactionId'
      AND object_id = OBJECT_ID(N'dbo.ControleFinanceiro')
)
BEGIN
    CREATE INDEX IX_ControleFinanceiro_PluggyTransactionId
        ON dbo.ControleFinanceiro (PluggyTransactionId)
        WHERE PluggyTransactionId IS NOT NULL;
END
GO
