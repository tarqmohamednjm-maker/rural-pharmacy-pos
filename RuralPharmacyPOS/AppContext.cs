using System;
using System.Configuration;
using System.IO;
using RuralPharmacyPOS.Data;
using RuralPharmacyPOS.Services;

namespace RuralPharmacyPOS
{
    public sealed class AppContext
    {
        public DbConnectionFactory DbFactory { get; }
        public DrugRepository DrugRepo { get; }
        public BatchRepository BatchRepo { get; }
        public PatientRepository PatientRepo { get; }
        public PrescriptionRepository RxRepo { get; }
        public SalesRepository SalesRepo { get; }
        public CustomFieldRepository CustomFieldRepo { get; }
        public Phase2Repository Phase2Repo { get; }

        public BarcodeCacheService BarcodeCache { get; }
        public DosageLabelService DosageLabels { get; }
        public ReceiptPrinterService Printer { get; }
        public PriceSyncService PriceSync { get; }
        public BackupService Backup { get; }
        public AuditService Audit { get; }

        public string PharmacyName { get; }
        public string LocalBackupDir { get; }

        public AppContext(string dbPath = null)
        {
            PharmacyName = ConfigurationManager.AppSettings["PharmacyName"] ?? "صيدلية دكتور سمير طنطاوي";
            LocalBackupDir = ConfigurationManager.AppSettings["LocalBackupDir"] ?? "backups";
            string resolvedDb = dbPath ?? ConfigurationManager.AppSettings["DatabasePath"] ?? "pharmacy.db";
            if (!Path.IsPathRooted(resolvedDb))
                resolvedDb = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, resolvedDb);

            DbFactory = new DbConnectionFactory(resolvedDb);
            SchemaInitializer.EnsureInitialized(DbFactory);

            DrugRepo = new DrugRepository(DbFactory);
            BatchRepo = new BatchRepository(DbFactory);
            PatientRepo = new PatientRepository(DbFactory);
            RxRepo = new PrescriptionRepository(DbFactory);
            SalesRepo = new SalesRepository(DbFactory);
            CustomFieldRepo = new CustomFieldRepository(DbFactory);
            Phase2Repo = new Phase2Repository(DbFactory);

            BarcodeCache = new BarcodeCacheService(DrugRepo);
            BarcodeCache.Reload();
            DosageLabels = new DosageLabelService { PharmacyName = PharmacyName };
            Printer = new ReceiptPrinterService { PharmacyName = PharmacyName };
            PriceSync = new PriceSyncService(DbFactory);
            Backup = new BackupService(DbFactory);
            Audit = new AuditService(DbFactory);
        }
    }
}
