using Autodesk.AutoCAD.Runtime;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(Nvk.Cad.NvkCommands))]

namespace Nvk.Cad
{
    /// <summary>Команды НВК-*. Бывший nvk-commands.lsp. Палитра шлёт эти имена через SendStringToExecute.</summary>
    public sealed class NvkCommands
    {
        [CommandMethod("НВК-ПОСТРОИТЬ", CommandFlags.UsePickSet)]
        public void Build() { NvkPipeline.Run(); }

        [CommandMethod("НВК-ПРОГОН", CommandFlags.UsePickSet)]
        public void Progon() { NvkPipeline.Run(); }

        [CommandMethod("НВК-ОБНОВИТЬ", CommandFlags.UsePickSet)]
        public void Update() { NvkPipeline.Run(); }

        [CommandMethod("НВК-ПАНЕЛЬ-ПРОГОН", CommandFlags.UsePickSet)]
        public void PanelBuild() { NvkPipeline.Run(); }

        [CommandMethod("НВК-ИНФО")]
        public void Info() { NvkPipeline.Info(); }

        [CommandMethod("NVKINFO")]
        public void InfoEn() { NvkPipeline.Info(); }

        [CommandMethod("НВК-ВВОД", CommandFlags.UsePickSet)]
        public void Input() { NvkPipeline.StageInput(true); }

        [CommandMethod("НВК-УЧАСТОК-ДОБ")]
        public void SiteAdd() { NvkSites.AddFromCommand(); }

        [CommandMethod("НВК-УЧАСТОК-УД")]
        public void SiteDel() { NvkSites.RemoveFromCommand(); }

        [CommandMethod("НВК-УЧАСТОК")]
        public void SiteGo()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var opt = new Autodesk.AutoCAD.EditorInput.PromptIntegerOptions("\nНомер участка: ");
            opt.AllowNone = false;
            opt.LowerLimit = 1;
            opt.UpperLimit = 99;
            var res = doc.Editor.GetInteger(opt);
            if (res.Status != Autodesk.AutoCAD.EditorInput.PromptStatus.OK) return;
            NvkSites.Select(res.Value - 1);
        }

        [CommandMethod("НВК-ДАМП", CommandFlags.UsePickSet)]
        public void Dump() { NvkPipeline.Dump(); }

        [CommandMethod("НВК-ПАНЕЛЬ-ДАМП", CommandFlags.UsePickSet)]
        public void PanelDump() { NvkPipeline.Dump(); }

        [CommandMethod("НВК-СЕЧЕНИЯ", CommandFlags.UsePickSet)]
        public void Cs()
        {
            NvkPipeline.StageConfig();
            NvkPipeline.StageInput(false);
            NvkPipeline.StageDomain();
            NvkPipeline.StageCs();
            NvkPipeline.SaveNod();
        }

        [CommandMethod("НВК-ПРОФИЛЬ", CommandFlags.UsePickSet)]
        public void Ep()
        {
            NvkPipeline.StageConfig();
            NvkPipeline.StageInput(false);
            NvkPipeline.StageDomain();
            NvkPipeline.StageEp();
            NvkPipeline.SaveNod();
        }

        [CommandMethod("НВК-ПОДПИСИ")]
        public void Poper()
        {
            NvkPipeline.StagePoper();
            NvkPipeline.SaveNod();
        }

        [CommandMethod("НВК-ОБЪЁМЫ", CommandFlags.UsePickSet)]
        public void Vol()
        {
            NvkPipeline.RefreshVolTexts();
        }

        [CommandMethod("НВК-ОБЪЁМЫ-ТЕКСТ")]
        public void VolText()
        {
            NvkPipeline.RefreshVolTexts();
        }

        [CommandMethod("НВК-ПАНЕЛЬ-ОБЪЁМЫ")]
        public void PanelVol()
        {
            NvkPipeline.RefreshVolTexts();
        }

        [CommandMethod("НВК-ПЛАН", CommandFlags.UsePickSet)]
        public void Plan()
        {
            NvkPipeline.StageConfig();
            NvkPipeline.StageInput(false);
            NvkPipeline.StageDomain();
            NvkPipeline.StagePlan();
            NvkPipeline.SaveNod();
        }

        [CommandMethod("НВК-ЛИСТЫ")]
        public void Sheets()
        {
            NvkPipeline.StageSheets();
            NvkPipeline.SaveNod();
        }

        [CommandMethod("НВК-ЛИСТ-СНЯТЬ")]
        public void SheetSnapCmd()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            string msg = SheetSnapStore.Capture(doc);
            doc.Editor.WriteMessage("\n" + msg);
        }

        [CommandMethod("NVKSHEETSNAP")]
        public void SheetSnapEn() { SheetSnapCmd(); }

        [CommandMethod("НВК-ЛИСТ-БЛОК")]
        public void SheetBlocks()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            doc.Editor.WriteMessage("\n[НВК] " + WellSheetNotes.ReplaceAll());
        }

        [CommandMethod("NVKSHEETBLOCK")]
        public void SheetBlocksEn() { SheetBlocks(); }

        [CommandMethod("НВК-ЛИСТ-НАБРАТЬ")]
        public void SheetSeed()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            WellSheetNotes.EnsureDefs();
            doc.Editor.WriteMessage("\n[НВК] " + WellSheetNotes.SeedReport());
        }

        [CommandMethod("NVKWELLSEED")]
        public void SheetSeedEn() { SheetSeed(); }

        [CommandMethod("НВК-ЛИСТ-ПРАВИТЬ")]
        public void SheetEdit()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            string name = WellSheetNotes.BlockToEdit();
            if (string.IsNullOrEmpty(name))
            {
                doc.Editor.WriteMessage("\n[НВК] блок листа не найден");
                return;
            }
            short bed = 0;
            try
            {
                object raw = AcadApp.GetSystemVariable("BLOCKEDITOR");
                if (raw is short sh) bed = sh;
                else if (raw is int iv) bed = (short)iv;
            }
            catch (System.Exception) { }
            if (bed != 0)
            {
                doc.Editor.WriteMessage("\n[НВК] закрой редактор блока и открой лист снова");
                return;
            }
            doc.Editor.WriteMessage("\n[НВК] редактор " + name);
            try
            {
                // BEDIT без дефиса открывает окно выбора. -BEDIT входит в редактор.
                doc.Editor.Command("_.-BEDIT", name);
            }
            catch (System.Exception ex)
            {
                doc.Editor.WriteMessage("\n[НВК] " + ex.Message);
                doc.SendStringToExecute("_.-BEDIT\n" + name + "\n", true, false, false);
            }
        }

        [CommandMethod("NVKSHEETEDIT")]
        public void SheetEditEn() { SheetEdit(); }

        [CommandMethod("НВК-ЛИСТ-ПАРАМ")]
        public void SheetPageCmd()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            string msg = SheetSnapStore.ApplyDefaultToAll(doc);
            doc.Editor.WriteMessage("\n" + msg);
        }

        [CommandMethod("NVKSHEETPAGE")]
        public void SheetPageEn() { SheetPageCmd(); }

        [CommandMethod("НВК-ОЧИСТИТЬ")]
        public void Clean() { NvkPipeline.Clean(); }

        [CommandMethod("НВК-ПАНЕЛЬ-ОЧИСТИТЬ")]
        public void PanelClean() { NvkPipeline.Clean(); }

        [CommandMethod("НВК-ДВИГАТЬ")]
        public void Move()
        {
            NvkMover.MoveLisp(null);
            NvkPipeline.SaveNod();
        }

        [CommandMethod("NVKMOVE")]
        public void MoveEn() { Move(); }

        [CommandMethod("НВК-СБРОС")]
        public void Reset()
        {
            NvkPipeline.ResetInserts();
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc != null)
                doc.Editor.WriteMessage("\n[НВК] точки вставки сброшены. Трубы и TIN на месте.");
        }

        [CommandMethod("НВК-СЛОИ")]
        public void Layers()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            NvkLayers.EnsureAll(doc.Database);
            doc.Editor.WriteMessage("\n[НВК] слои NVK-* и AppID готовы.");
        }

        [CommandMethod("НВК-СТРОКИ")]
        public void Rows() { NvkPalette.ShowRows(); }

        [CommandMethod("НВК-РАНДОМ")]
        public void RandomAll()
        {
            NvkSession.FreshRandom = true;
            NvkSession.FreshRandomKind = 0;
            NvkSession.WellFactFresh = true;
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc != null)
                doc.Editor.WriteMessage("\n[НВК] новый набор случайных отклонений по всем уровням.");
            NvkPipeline.Run();
        }

        [CommandMethod("НВК-ПАНЕЛЬ-РАНДОМ")]
        public void PanelRandom() { RandomAll(); }

        [CommandMethod("NVK-UI-PRIMENIT")]
        public void ApplyUi()
        {
            NvkPipeline.ApplyTable();
            NvkPipeline.SaveNod();
        }

        [CommandMethod("НВК-НАСТРОЙКИ")]
        public void Settings()
        {
            NvkPalette.Show();
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc != null)
                doc.Editor.WriteMessage("\n[НВК] настройки — на панели слева.");
        }
    }
}
