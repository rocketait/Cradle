CREATE TABLE [dbo].[ServerConfigs]
(
    [Key]       NVARCHAR(100)  NOT NULL,
    [Value]     NVARCHAR(1000) NOT NULL,
    [UpdatedAt] DATETIME2(7)   NOT NULL,

    CONSTRAINT [PK_ServerConfigs] PRIMARY KEY CLUSTERED ([Key] ASC)
);
GO
