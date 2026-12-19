using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;

static partial class DeliveryStoryPlayCheck
{
    static MainMenu catalogueMenu;
    static PauseMenu cataloguePause;
    static TreasureCatalogue testCatalogue;
    static float catalogueTime;
    static int catalogueMeals, catalogueOwned;

    static void CheckCatalogue()
    {
        if (step == 1)
        {
            catalogueMenu = Object.FindAnyObjectByType<MainMenu>();
            if (!catalogueMenu) return;
            var buttons = catalogueMenu.GetComponentsInChildren<Button>(true);
            var button = System.Array.Find(buttons, b => b.name == "TreasureCatalogueButton");
            Check(button && button.GetComponentInChildren<TMP_Text>().text == "道具一覽", "Title menu has a catalogue entry");
            button.onClick.Invoke();
            testCatalogue = Object.FindAnyObjectByType<TreasureCatalogue>();
            Check(testCatalogue && testCatalogue.TotalCount == 20 && testCatalogue.PageCount == 5,
                "Catalogue contains all twenty database items across five pages");
            var seenIds = new HashSet<string>();
            for (int page = 0; page < testCatalogue.PageCount; page++)
            {
                testCatalogue.SetPage(page);
                CheckCatalogueLabels();
                var rows = Read<GameObject[]>(testCatalogue, "rows");
                var names = Read<TMP_Text[]>(testCatalogue, "names");
                var desc = Read<TMP_Text[]>(testCatalogue, "descriptions");
                for (int i = 0; i < rows.Length; i++)
                {
                    if (!rows[i].activeSelf) continue;
                    string id = rows[i].name.Substring("Treasure-".Length);
                    var source = System.Array.Find(TreasureDatabase.Load().treasures, t => t.id == id);
                    Check(source && seenIds.Add(id) && names[i].text == source.displayName && desc[i].text == source.description,
                        "Catalogue name and effect match source: " + id);
                    if (source.level == 3)
                    {
                        var text = names[i];
                        Check(text.textInfo.characterCount == 2 &&
                            text.textInfo.characterInfo[0].elementType == TMP_TextElementType.Sprite &&
                            text.textInfo.characterInfo[1].elementType == TMP_TextElementType.Sprite &&
                            text.textInfo.characterInfo[0].textElement.unicode == 0x26A1 &&
                            text.textInfo.characterInfo[1].textElement.unicode == 0x1F6D0,
                            "Report card renders both correct emoji sprites");
                    }
                }
            }
            Check(seenIds.Count == 20, "Every treasure appears exactly once");
            testCatalogue.SetPage(-1);
            Check(testCatalogue.Page == 0 && !Read<Button>(testCatalogue,"previous").interactable, "First page cannot go backwards");
            step = 2;
            Wait(.4);
        }
        else if (step == 2)
        {
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work + "catalogue-first.png"));
            step = 20;
            Wait(.3);
        }
        else if (step == 20)
        {
            testCatalogue.SetPage(999);
            Check(testCatalogue.Page == 4 && !Read<Button>(testCatalogue,"next").interactable, "Last page cannot advance further");
            step = 21;
            Wait(.4);
        }
        else if (step == 21)
        {
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work + "catalogue-last.png"));
            step = 3;
            Wait(.3);
        }
        else if (step == 3)
        {
            testCatalogue.BackButton.onClick.Invoke();
            Check(!testCatalogue.gameObject.activeSelf && Read<GameObject>(catalogueMenu,"mainPage").activeSelf,
                "Return button restores the title menu");
            catalogueMenu.StartChallenge();
            step = 4;
            Wait(1);
        }
        else if (step == 4)
        {
            run = DeliveryRun.Instance;
            if (!run || !Object.FindAnyObjectByType<DeliveryHUD>()) return;
            run.Advance();
            if (run.Phase == DeliveryPhase.Tutorial) run.Advance();
            view = run.GetComponent<DeliveryStoryView>();
            ReadDialogue();
            catalogueTime = run.Remaining;
            catalogueMeals = PlayerStats.Deliveries;
            catalogueOwned = TreasureInventory.Owned.Count;
            cataloguePause = Object.FindAnyObjectByType<PauseMenu>();
            cataloguePause.Pause();
            var button = System.Array.Find(cataloguePause.GetComponentsInChildren<Button>(true),b => b.name == "TreasureCatalogueButton");
            Check(button, "Pause menu has a catalogue entry");
            button.onClick.Invoke();
            testCatalogue = Object.FindAnyObjectByType<TreasureCatalogue>();
            Check(PauseMenu.IsPaused && Time.timeScale == 0 && AudioListener.pause && testCatalogue,
                "Opening the pause catalogue keeps gameplay and audio paused");
            CheckCatalogueLabels();
            step = 5;
            Wait(.4);
        }
        else if (step == 5)
        {
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(Work + "catalogue-pause.png"));
            testKeyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(testKeyboard, new KeyboardState(Key.Escape));
            step = 6;
            Wait(.15);
        }
        else if (step == 6)
        {
            Check(!testCatalogue.gameObject.activeSelf && PauseMenu.IsPaused,
                "Escape returns from catalogue to pause without resuming gameplay");
            RemoveTestInput();
            cataloguePause.ShowTreasures();
            testPad = InputSystem.AddDevice<Gamepad>();
            InputSystem.QueueStateEvent(testPad, new GamepadState().WithButton(GamepadButton.East));
            step = 7;
            Wait(.15);
        }
        else if (step == 7)
        {
            Check(!testCatalogue.gameObject.activeSelf && PauseMenu.IsPaused,
                "Gamepad B returns from catalogue to pause without resuming gameplay");
            RemoveTestInput();
            cataloguePause.ShowTreasures();
            cataloguePause.Resume();
            Check(!testCatalogue.gameObject.activeSelf && !PauseMenu.IsPaused && !AudioListener.pause && Time.timeScale == 1,
                "Resume also closes the catalogue and restores gameplay");
            Check(run.Remaining == catalogueTime && PlayerStats.Deliveries == catalogueMeals && TreasureInventory.Owned.Count == catalogueOwned,
                "Browsing does not change the timer, meals or owned treasures");
            End("PASS catalogue data, layout, glyphs, title entry, pause entry, keyboard and gamepad back, resume");
        }
    }

    static void CheckCatalogueLabels()
    {
        foreach (var label in testCatalogue.GetComponentsInChildren<TMP_Text>())
        {
            label.ForceMeshUpdate();
            foreach (char ch in label.text)
                if (!char.IsWhiteSpace(ch) && !char.IsSurrogate(ch) && ch != '⚡') CheckGlyph(label.font, ch);
            Check(label.preferredHeight <= label.rectTransform.rect.height + 1,
                $"Catalogue text fits its panel: {label.name} ({label.preferredHeight:F1}/{label.rectTransform.rect.height:F1})");
        }
    }
}
