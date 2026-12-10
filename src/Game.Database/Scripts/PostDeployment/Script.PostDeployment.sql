/*
Post-Deployment Script — runs after schema deployment via Visual Studio Publish or SqlPackage.
Idempotently ensures at least one administrator account ('TestAdmin') exists on fresh databases.
*/

IF NOT EXISTS (SELECT 1 FROM [dbo].[Accounts] WHERE [IsAdmin] = 1)
BEGIN
    IF EXISTS (SELECT 1 FROM [dbo].[Accounts] WHERE LOWER([DisplayName]) = N'testadmin')
    BEGIN
        UPDATE [dbo].[Accounts]
        SET [IsAdmin] = 1
        WHERE LOWER([DisplayName]) = N'testadmin';
    END
    ELSE
    BEGIN
        INSERT INTO [dbo].[Accounts] ([Id], [DisplayName], [HighestStageReached], [IsAdmin], [CreatedAt])
        VALUES (NEWID(), N'TestAdmin', N'Foundation', 1, SYSUTCDATETIME());
    END
END;
GO
