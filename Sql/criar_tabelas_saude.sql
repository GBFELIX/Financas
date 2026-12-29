-- ============================================================================
-- Script SQL Server / Azure SQL - Modulo de Saude
-- Tabelas: ConsultasMedicas e DocumentosSaude (Prontuarios, Receitas, Exames)
-- Seguro para rodar mais de uma vez (idempotente).
-- ============================================================================

IF OBJECT_ID(N'dbo.ConsultasMedicas', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ConsultasMedicas (
        Id            INT IDENTITY(1,1) NOT NULL,
        Especialidade NVARCHAR(100)     NOT NULL,
        Medico        NVARCHAR(120)     NULL,
        Local         NVARCHAR(150)     NULL,
        DataHora      DATETIME2         NOT NULL,
        Status        NVARCHAR(20)      NOT NULL CONSTRAINT DF_ConsultasMedicas_Status DEFAULT N'Agendada',
        Motivo        NVARCHAR(250)     NULL,
        Diagnostico   NVARCHAR(1000)    NULL,
        Observacoes   NVARCHAR(1000)    NULL,
        Valor         DECIMAL(18,2)     NULL,
        Dono          NVARCHAR(20)      NOT NULL CONSTRAINT DF_ConsultasMedicas_Dono DEFAULT N'Gabriel',
        DataCadastro  DATETIME2         NOT NULL CONSTRAINT DF_ConsultasMedicas_DataCadastro DEFAULT GETDATE(),
        CONSTRAINT PK_ConsultasMedicas PRIMARY KEY CLUSTERED (Id)
    );

    CREATE INDEX IX_ConsultasMedicas_Dono_Status_DataHora
        ON dbo.ConsultasMedicas (Dono, Status, DataHora);
END
GO

IF OBJECT_ID(N'dbo.DocumentosSaude', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DocumentosSaude (
        Id                  INT IDENTITY(1,1) NOT NULL,
        Tipo                NVARCHAR(30)      NOT NULL CONSTRAINT DF_DocumentosSaude_Tipo DEFAULT N'Prontuario',
        Titulo              NVARCHAR(150)     NOT NULL,
        DataDocumento       DATETIME2         NOT NULL,
        Medico              NVARCHAR(120)     NULL,
        Especialidade       NVARCHAR(100)     NULL,
        Descricao           NVARCHAR(2000)    NULL,
        PathArquivo         NVARCHAR(300)     NULL,
        NomeArquivoOriginal NVARCHAR(200)     NULL,
        ConsultaMedicaId    INT               NULL,
        Dono                NVARCHAR(20)      NOT NULL CONSTRAINT DF_DocumentosSaude_Dono DEFAULT N'Gabriel',
        DataCadastro        DATETIME2         NOT NULL CONSTRAINT DF_DocumentosSaude_DataCadastro DEFAULT GETDATE(),
        CONSTRAINT PK_DocumentosSaude PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_DocumentosSaude_ConsultasMedicas
            FOREIGN KEY (ConsultaMedicaId)
            REFERENCES dbo.ConsultasMedicas (Id)
            ON DELETE SET NULL
    );

    CREATE INDEX IX_DocumentosSaude_Dono_Tipo_DataDocumento
        ON dbo.DocumentosSaude (Dono, Tipo, DataDocumento DESC);

    CREATE INDEX IX_DocumentosSaude_ConsultaMedicaId
        ON dbo.DocumentosSaude (ConsultaMedicaId);
END
GO
