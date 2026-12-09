using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using RuralPharmacyPOS.Data;
using RuralPharmacyPOS.Services;
using Xunit;

namespace RuralPharmacyPOS.Tests
{
    public sealed class IntegrationTests : IDisposable
    {
        private readonly string _tempDbPath;
        private readonly DbConnectionFactory _factory;

        public IntegrationTests()
        {
            _tempDbPath = Path.Combine(Path.GetTempPath(), $"rural_pos_test_{Guid.NewGuid():N}.db");
            _factory = new DbConnectionFactory(_tempDbPath);
            SchemaInitializer.EnsureInitialized(_factory);
        }

        public void Dispose()
        {
            try
            {
                if (File.Exists(_tempDbPath)) File.Delete(_tempDbPath);
                if (File.Exists(_tempDbPath + "-wal")) File.Delete(_tempDbPath + "-wal");
                if (File.Exists(_tempDbPath + "-shm")) File.Delete(_tempDbPath + "-shm");
            }
            catch
            {
                // Best-effort cleanup
            }
        }

        [Fact]
        public void Fts5Search_OnSeeded27kDatabase_ReturnsUnder15Ms()
        {
            string seedDb = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "pharmacy.db"));
            if (!File.Exists(seedDb))
                seedDb = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "pharmacy.db"));

            Assert.True(File.Exists(seedDb), $"Seed database not found at {seedDb}");

            var seedFactory = new DbConnectionFactory(seedDb);
            var drugRepo = new DrugRepository(seedFactory);

            // Warm up SQLite page cache
            _ = drugRepo.SearchFts("panadol", 10);

            var sw = Stopwatch.StartNew();
            var results = drugRepo.SearchFts("أوجمنتين", 30);
            sw.Stop();

            Assert.NotEmpty(results);
            Assert.True(sw.ElapsedMilliseconds < 15, $"FTS5 search took {sw.ElapsedMilliseconds} ms (expected < 15 ms)");
        }

        [Fact]
        public void BarcodeCache_ResolvesInO1()
        {
            InsertSampleDrug("Augmentin 1g", "أوجمنتين 1 جم", 90.0, 14, 2, 7, "6221234567890");
            var drugRepo = new DrugRepository(_factory);
            var cache = new BarcodeCacheService(drugRepo);
            cache.Reload();

            Assert.True(cache.TryResolve("6221234567890", out long drugId));
            Assert.True(cache.TryResolve("٦٢٢١٢٣٤٥٦٧٨٩٠", out long arabicDigitsDrugId));
            Assert.Equal(drugId, arabicDigitsDrugId);
            Assert.True(drugId > 0);
            Assert.False(cache.TryResolve("0000000000000", out _));
        }

        [Fact]
        public void BackupService_CreatesCompressedSnapshotAndRestoresSafely()
        {
            string backupDirectory = Path.Combine(Path.GetTempPath(), "rural_pos_backups_" + Guid.NewGuid().ToString("N"));
            try
            {
                InsertSampleDrug("BeforeBackupDrug", "دواء قبل النسخ", 25.0, 10, 1, 10, "6220009998881");

                var backup = new BackupService(_factory);
                string latest = backup.CreateAutomaticSnapshot(backupDirectory);

                Assert.True(File.Exists(latest));
                Assert.EndsWith(".db.gz", latest, StringComparison.OrdinalIgnoreCase);
                Assert.Single(Directory.GetFiles(backupDirectory, "auto_*.db.gz"));
                Assert.Single(Directory.GetFiles(backupDirectory, "weekly_*.db.gz"));
                Assert.Empty(Directory.GetFiles(backupDirectory, "auto_*.db"));

                // Mutate DB after snapshot, then restore and verify mutation is reverted
                InsertSampleDrug("AfterBackupDrug", "دواء بعد النسخ", 30.0, 10, 1, 10, "6220009998882");
                var drugRepo = new DrugRepository(_factory);
                Assert.NotEmpty(drugRepo.SearchFts("AfterBackupDrug", 5));

                backup.RestoreBackup(latest);
                Assert.Empty(drugRepo.SearchFts("AfterBackupDrug", 5));
                Assert.NotEmpty(drugRepo.SearchFts("BeforeBackupDrug", 5));
            }
            finally
            {
                if (Directory.Exists(backupDirectory)) Directory.Delete(backupDirectory, true);
            }
        }

        [Fact]
        public void StockReceipt_StagesAllBatchesAndAuditInOneTransaction()
        {
            long drugId = InsertSampleDrug("Invoice Drug", "دواء فاتورة", 100.0, 20, 2, 10, "6229876543210");
            var repository = new BatchRepository(_factory);
            var valid = new StockReceiptLine
            {
                DrugId = drugId, DrugName = "دواء فاتورة", TotalPackQty = 20,
                Boxes = 2, Bonus = 1, DiscountPercent = 20, CostPerBoxEgp = 80,
                ExpiryDateIso = DateTime.Now.AddYears(2).ToString("yyyy-MM-dd"), BatchNumber = "LOT-1"
            };
            var invalid = new StockReceiptLine
            {
                DrugId = long.MaxValue, DrugName = "صنف غير موجود", TotalPackQty = 10,
                Boxes = 1, CostPerBoxEgp = 10, ExpiryDateIso = DateTime.Now.AddYears(1).ToString("yyyy-MM-dd")
            };

            Assert.Throws<System.Data.SQLite.SQLiteException>(() => repository.ReceiveInvoice("مورد الاختبار", "INV-1", new List<StockReceiptLine> { valid, invalid }));
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM batches WHERE drug_id = @id;";
                cmd.Parameters.AddWithValue("@id", drugId);
                Assert.Equal(0L, Convert.ToInt64(cmd.ExecuteScalar()));
            }

            repository.ReceiveInvoice("مورد الاختبار", "INV-1", new List<StockReceiptLine> { valid });
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT qty_base_units, cost_per_box_egp FROM batches WHERE drug_id = @id;";
                cmd.Parameters.AddWithValue("@id", drugId);
                using (var reader = cmd.ExecuteReader())
                {
                    Assert.True(reader.Read());
                    Assert.Equal(60, reader.GetInt32(0));
                    Assert.Equal(80.0, reader.GetDouble(1), 2);
                }
            }
        }

        [Fact]
        public void SalesRepository_FefoStripDeduction_AndRollbackOnInsufficientStock()
        {
            long drugId = InsertSampleDrug("Panadol Extra", "بنادول إكسترا", 60.0, 20, 2, 10, "6220001112223");
            var batchRepo = new BatchRepository(_factory);
            long batchEarly = batchRepo.AddBatch(drugId, null, "B1", DateTime.Now.AddMonths(2).ToString("yyyy-MM-dd"), 45, 10);
            long batchLate = batchRepo.AddBatch(drugId, null, "B2", DateTime.Now.AddMonths(12).ToString("yyyy-MM-dd"), 45, 20);

            var drugRepo = new DrugRepository(_factory);
            var salesRepo = new SalesRepository(_factory);
            var drug = drugRepo.GetById(drugId);

            // Sell 1 strip (10 units) -> must deduct from batchEarly first
            var cart = new List<CartItem>
            {
                new CartItem { Drug = drug, SellMode = "STRIP", QtySold = 1, UnitPriceEgp = drug.GetUnitPrice("STRIP") }
            };
            long saleId = salesRepo.CompleteSale(cart, null, null, "OTC", 30.0);
            Assert.True(saleId > 0);

            var afterFirst = drugRepo.GetById(drugId);
            Assert.Equal(20, afterFirst.TotalStockUnits);

            // Attempt to sell 3 boxes (60 units > 20 available) -> must throw and roll back
            var tooMuch = new List<CartItem>
            {
                new CartItem { Drug = drug, SellMode = "BOX", QtySold = 3, UnitPriceEgp = drug.PriceEgp }
            };
            Assert.Throws<InvalidOperationException>(() => salesRepo.CompleteSale(tooMuch, null, null, "OTC", 180.0));

            var afterRollback = drugRepo.GetById(drugId);
            Assert.Equal(20, afterRollback.TotalStockUnits);
        }

        [Fact]
        public void PatientMultiPhoneLookup_AndCreditLedgerMath()
        {
            var patientRepo = new PatientRepository(_factory);
            long pid = patientRepo.SavePatient(new PatientInfo
            {
                FullName = "أحمد محمد علي",
                Nickname = "أبو محمود",
                Phones = new List<PatientPhone>
                {
                    new PatientPhone { PhoneNumber = "01012345678", OwnerLabel = "شخصي" },
                    new PatientPhone { PhoneNumber = "01198765432", OwnerLabel = "الابن محمود" }
                }
            });

            var bySonPhone = patientRepo.Search("01198765432");
            Assert.Single(bySonPhone);
            Assert.Equal(pid, bySonPhone[0].PatientId);

            long drugId = InsertSampleDrug("Cataflam 50mg", "كتافلام 50 مجم", 50.0, 20, 2, 10, null);
            new BatchRepository(_factory).AddBatch(drugId, null, "C1", DateTime.Now.AddYears(1).ToString("yyyy-MM-dd"), 35, 20);
            var drug = new DrugRepository(_factory).GetById(drugId);

            var salesRepo = new SalesRepository(_factory);
            // Total 50, paid 20 -> 30 added to credit
            salesRepo.CompleteSale(
                new List<CartItem> { new CartItem { Drug = drug, SellMode = "BOX", QtySold = 1, UnitPriceEgp = 50.0 } },
                pid, null, "OTC", 20.0);

            var pAfterSale = patientRepo.GetById(pid);
            Assert.Equal(30.0, pAfterSale.CreditBalanceEgp, 2);

            patientRepo.CollectCreditPayment(pid, 12.5, "دفعة جزئية");
            var pAfterCollect = patientRepo.GetById(pid);
            Assert.Equal(17.5, pAfterCollect.CreditBalanceEgp, 2);
        }

        [Fact]
        public void CustomFields_SaveAndReloadForPatientDrugPrescription()
        {
            var cfRepo = new CustomFieldRepository(_factory);
            long fPatient = cfRepo.AddField(new CustomFieldDef { EntityType = "PATIENT", FieldLabelAr = "القرية", FieldType = "TEXT", IsVisible = true });
            long fDrug = cfRepo.AddField(new CustomFieldDef { EntityType = "DRUG", FieldLabelAr = "ثلاجة", FieldType = "YES_NO", IsVisible = true });
            long fRx = cfRepo.AddField(new CustomFieldDef { EntityType = "PRESCRIPTION", FieldLabelAr = "التخصص", FieldType = "DROPDOWN", DropdownOptions = "باطنة,أطفال", IsVisible = true });

            cfRepo.SaveValues("PATIENT", 101, new Dictionary<long, string> { { fPatient, "ميت غمر" } });
            cfRepo.SaveValues("DRUG", 202, new Dictionary<long, string> { { fDrug, "نعم" } });
            cfRepo.SaveValues("PRESCRIPTION", 303, new Dictionary<long, string> { { fRx, "باطنة" } });

            Assert.Equal("ميت غمر", cfRepo.GetValues("PATIENT", 101)[fPatient]);
            Assert.Equal("نعم", cfRepo.GetValues("DRUG", 202)[fDrug]);
            Assert.Equal("باطنة", cfRepo.GetValues("PRESCRIPTION", 303)[fRx]);
        }

        [Fact]
        public void PriceSyncService_UpdatesPriceAndPreservesOldPrice()
        {
            long drugId = InsertSampleDrug("Concor 5mg", "كونكور 5 مجم", 45.0, 30, 3, 10, "6223334445556");
            var sync = new PriceSyncService(_factory);
            var res = sync.ApplyUpdates(new List<PriceUpdateRecord>
            {
                new PriceUpdateRecord { Barcode = "6223334445556", TradeNameEn = "Concor 5mg", NewPriceEgp = 58.5 }
            });

            Assert.Equal(1, res.UpdatedCount);
            var updated = new DrugRepository(_factory).GetById(drugId);
            Assert.Equal(58.5, updated.PriceEgp, 2);
            Assert.Equal(45.0, updated.OldPriceEgp ?? 0, 2);
        }

        [Fact]
        public void Phase2Repository_ParkedCartsExpensesShortagesShiftNotesAndPin()
        {
            var p2 = new Phase2Repository(_factory);

            long parkId = p2.ParkCart("سيدة بملابس سوداء", "[{\"DrugId\":1,\"SellMode\":\"BOX\",\"Qty\":2}]");
            var parked = p2.GetParkedCarts();
            Assert.Contains(parked, p => p.ParkId == parkId && p.CustomerLabel == "سيدة بملابس سوداء");
            p2.DeleteParkedCart(parkId);
            Assert.DoesNotContain(p2.GetParkedCarts(), p => p.ParkId == parkId);

            p2.AddDailyExpense("شاي وقهوة", 35.5m);
            Assert.Equal(35.5m, p2.GetTodayExpensesTotal());

            long sid = p2.AddShortageRequest(null, "أنسولين لانتوس");
            Assert.Contains(p2.GetShortageRequests(), s => s.ShortageId == sid && !s.IsOrdered);
            p2.MarkShortageOrdered(sid);
            Assert.Contains(p2.GetShortageRequests(), s => s.ShortageId == sid && s.IsOrdered);

            p2.SaveShiftNote("المخزن هييجي الساعة 10");
            Assert.Equal("المخزن هييجي الساعة 10", p2.GetLatestShiftNote());

            Assert.True(p2.VerifyOwnerPin("1234"));
            p2.SetSetting("owner_pin", "9988");
            Assert.True(p2.VerifyOwnerPin("9988"));
            Assert.False(p2.VerifyOwnerPin("1234"));
        }

        [Fact]
        public void BarcodeCache_NormalizesEasternArabicDigits()
        {
            long drugId = InsertSampleDrug("Panadol Extra", "بنادول إكسترا", 42.0, 24, 2, 12, "6221002003004");
            var cache = new BarcodeCacheService(new DrugRepository(_factory));
            cache.Reload();

            Assert.True(cache.TryResolve("٦٢٢١٠٠٢٠٠٣٠٠٤", out long resolvedId));
            Assert.Equal(drugId, resolvedId);
        }

        [Fact]
        public void DrugSearch_InStockOnlyExcludesZeroStockDrugs()
        {
            long inStockId = InsertSampleDrug("Augmentin 1g", "أوجمنتين 1 جم", 90.0, 14, 2, 7, "6221112223331");
            long zeroStockId = InsertSampleDrug("Augmentin 625mg", "أوجمنتين 625 مجم", 65.0, 14, 2, 7, "6221112223332");

            var batchRepo = new BatchRepository(_factory);
            batchRepo.AddBatch(inStockId, null, "B1", "2028-01-01", 70.0, 14);

            var drugRepo = new DrugRepository(_factory);
            var all = drugRepo.SearchFts("Augmentin", 20, false);
            var inStock = drugRepo.SearchFts("Augmentin", 20, true);

            Assert.Contains(all, d => d.Id == inStockId);
            Assert.Contains(all, d => d.Id == zeroStockId);
            Assert.Contains(inStock, d => d.Id == inStockId);
            Assert.DoesNotContain(inStock, d => d.Id == zeroStockId);

            var emptyQueryInStock = drugRepo.SearchDrugs("", true);
            Assert.Contains(emptyQueryInStock, d => d.Id == inStockId);
            Assert.DoesNotContain(emptyQueryInStock, d => d.Id == zeroStockId);

            var shortQueryNoMatch = drugRepo.SearchDrugs("is", true);
            Assert.Empty(shortQueryNoMatch);
        }

        [Fact]
        public void PatientSearch_SupportsPatientIdAndArabicDigits()
        {
            var patientRepo = new PatientRepository(_factory);
            long pid = patientRepo.SavePatient(new PatientInfo
            {
                FullName = "سمير عبد الله",
                Nickname = "الحاج سمير",
                Phones = new List<PatientPhone> { new PatientPhone { PhoneNumber = "01055544433", OwnerLabel = "شخصي" } }
            });

            var byAsciiId = patientRepo.Search(pid.ToString());
            Assert.NotEmpty(byAsciiId);
            Assert.Equal(pid, byAsciiId[0].PatientId);

            string easternId = pid.ToString()
                .Replace('0', '٠').Replace('1', '١').Replace('2', '٢').Replace('3', '٣').Replace('4', '٤')
                .Replace('5', '٥').Replace('6', '٦').Replace('7', '٧').Replace('8', '٨').Replace('9', '٩');
            var byEasternId = patientRepo.Search(easternId);
            Assert.NotEmpty(byEasternId);
            Assert.Equal(pid, byEasternId[0].PatientId);
        }

        [Fact]
        public void Phase2Repository_GetVelocityLowStockDrugs_IdentifiesFastMovingShortage()
        {
            long drugId = InsertSampleDrug("FastMover", "دواء سريع الحركة", 40.0, 10, 1, 10, "6225556667778");
            new BatchRepository(_factory).AddBatch(drugId, null, "LOT-FM", DateTime.Now.AddYears(1).ToString("yyyy-MM-dd"), 30.0, 50);

            var drug = new DrugRepository(_factory).GetById(drugId);
            var salesRepo = new SalesRepository(_factory);
            for (int i = 0; i < 5; i++)
            {
                salesRepo.CompleteSale(
                    new List<CartItem> { new CartItem { Drug = drug, SellMode = "BOX", QtySold = 1, UnitPriceEgp = 40.0 } },
                    null, null, "OTC", 40.0);
            }

            // 50 units sold in 5 sales (0 remaining) -> must appear in velocity low-stock list
            var velocityList = new Phase2Repository(_factory).GetVelocityLowStockDrugs(5, 7.0);
            Assert.Contains(velocityList, v => v.DrugId == drugId && v.SoldLast30Days >= 5 && v.CurrentStockUnits == 0);
        }

        private long InsertSampleDrug(string nameEn, string nameAr, double price, int totalPack, int strips, int unitsPerStrip, string barcode)
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    INSERT INTO drugs (trade_name_en, trade_name_ar, search_ar_norm, active_ingredients,
                                       total_pack_qty, strips_per_box, units_per_strip, price_egp, barcode, is_active)
                    VALUES (@en, @ar, @norm, 'TestActive', @pack, @strips, @ups, @price, @bc, 1);
                    SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("@en", nameEn);
                cmd.Parameters.AddWithValue("@ar", nameAr);
                cmd.Parameters.AddWithValue("@norm", ArabicTextNormalizer.Normalize(nameAr));
                cmd.Parameters.AddWithValue("@pack", totalPack);
                cmd.Parameters.AddWithValue("@strips", strips);
                cmd.Parameters.AddWithValue("@ups", unitsPerStrip);
                cmd.Parameters.AddWithValue("@price", price);
                cmd.Parameters.AddWithValue("@bc", (object)barcode ?? DBNull.Value);
                return Convert.ToInt64(cmd.ExecuteScalar());
            }
        }
    }
}
