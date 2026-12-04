-- Run in the target Azure SQL database after applying the EF migrations.
IF DATABASE_PRINCIPAL_ID(N'tfm_accounting_client') IS NULL
    CREATE ROLE [tfm_accounting_client];
GO

GRANT SELECT, INSERT, UPDATE ON OBJECT::[dbo].[OwnCompanies] TO [tfm_accounting_client];
GRANT SELECT, INSERT, UPDATE ON OBJECT::[dbo].[Partners] TO [tfm_accounting_client];
GRANT SELECT, INSERT, UPDATE ON OBJECT::[dbo].[Obligations] TO [tfm_accounting_client];
GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::[dbo].[InvoiceDetails] TO [tfm_accounting_client];
GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::[dbo].[PaymentEntries] TO [tfm_accounting_client];
GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::[dbo].[Attachments] TO [tfm_accounting_client];
GRANT SELECT, INSERT, UPDATE ON OBJECT::[dbo].[CostCategories] TO [tfm_accounting_client];
GRANT SELECT, INSERT, UPDATE ON OBJECT::[dbo].[PartnerTypes] TO [tfm_accounting_client];
GRANT SELECT, INSERT, UPDATE ON OBJECT::[dbo].[ObligationTypes] TO [tfm_accounting_client];
GRANT SELECT, INSERT, UPDATE ON OBJECT::[dbo].[InvoiceTypes] TO [tfm_accounting_client];
GRANT SELECT, INSERT, UPDATE ON OBJECT::[dbo].[PaymentMethods] TO [tfm_accounting_client];
GRANT SELECT, INSERT, UPDATE ON OBJECT::[dbo].[SettlementTypes] TO [tfm_accounting_client];
GO
