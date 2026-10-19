using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Automated Play Mode check of the MR scene in desktop mode (no headset):
/// places the board, builds a Cannon and a Gold Well, upgrades, sells, takes a screenshot.
/// Menu: Pocket Rift > Run Smoke Test   (batchmode: -executeMethod PocketRiftSmokeTest.Run, no -quit)
/// Result: Console lines "[Smoke]" and Docs/Screenshots/SmokeTest_Build.png
/// </summary>
[InitializeOnLoad]
public static class PocketRiftSmokeTest
{
    const string Key = "PocketRift_SmokeTest";
    const string StartKey = "PocketRift_SmokeTest_Start";
    static int errors;
    static int step;

    static PocketRiftSmokeTest()
    {
        if (SessionState.GetBool(Key, false))
        {
            EditorApplication.update += Tick;
            Application.logMessageReceived += OnLog;
        }
    }

    [MenuItem("Pocket Rift/Run Smoke Test")]
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/PocketRift_MR.unity");
        SessionState.SetBool(Key, true);
        SessionState.SetFloat(StartKey, 0f);
        EditorApplication.update += Tick;
        Application.logMessageReceived += OnLog;
        EditorApplication.EnterPlaymode();
    }

    static void OnLog(string msg, string stack, LogType type)
    {
        if ((type == LogType.Exception || type == LogType.Error) && !msg.Contains("[Smoke]") &&
            !msg.Contains("OpenXR") && !msg.Contains("XR") && !msg.Contains("Oculus") && !msg.Contains("OVR"))
        {
            errors++;
            Debug.Log("[Smoke] captured error: " + msg);
        }
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        float start = SessionState.GetFloat(StartKey, 0f);
        if (start <= 0f)
        {
            SessionState.SetFloat(StartKey, Time.realtimeSinceStartup);
            step = 0;
            return;
        }
        float t = Time.realtimeSinceStartup - start;
        try
        {
            if (step == 0 && t > 4f) { PlaceBoard(); step++; }
            else if (step == 1 && t > 6f) { BuildTwo(); step++; }
            else if (step == 2 && t > 8f) { UpgradeAndSell(); step++; }
            else if (step == 3 && t > 9f) { StartDrag(); step++; }
            else if (step == 4 && t > 10f) { Screenshot(); step++; }
            else if (step == 5 && t > 11f) { Finish(); step++; }
        }
        catch (Exception e)
        {
            errors++;
            Debug.Log("[Smoke] FAILED at step " + step + ": " + e);
            Finish();
            step = 99;
        }
    }

    static object Call(object target, string method, params object[] args) =>
        target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
              .Invoke(target, args);

    static void SetField(object target, string field, object value) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

    static void PlaceBoard()
    {
        var placer = UnityEngine.Object.FindFirstObjectByType<MRBoardPlacer>();
        var cam = placer.viewer.GetComponent<Camera>();
        // board on a virtual table in front of the camera
        Vector3 p = cam.transform.position + cam.transform.forward * 1.1f + Vector3.down * 0.6f;
        placer.board.Place(p, false, placer.viewer);
        Call(placer, "SetBoardVisible", true);
        Call(placer, "Confirm");
        Debug.Log($"[Smoke] board placed at {p}, scale {placer.board.transform.localScale.x:F3}, placing={placer.IsPlacing}");
    }

    static Vector2Int FreeCell(BuildGrid grid, int skip)
    {
        int found = 0;
        for (int j = 2; j < grid.Height - 2; j++)
            for (int i = 2; i < grid.Width - 2; i++)
                if (grid.CanBuild(new Vector2Int(i, j)) && found++ == skip) return new Vector2Int(i, j);
        throw new Exception("no free cell\n" + grid.DebugAscii());
    }

    static void BuildTwo()
    {
        var bm = UnityEngine.Object.FindFirstObjectByType<BuildManager>();
        bool ready = bm.grid.EnsureReady();
        Debug.Log($"[Smoke] grid ready={ready}, gold={GoldBank.Gold}, cards={UnityEngine.Object.FindObjectsByType<BuildCard>(FindObjectsSortMode.None).Length}");
        foreach (var (index, skip) in new[] { (2, 40), (3, 140) })
        {
            Call(bm, "BeginDrag", index);
            SetField(bm, "ghostCell", FreeCell(bm.grid, skip));
            SetField(bm, "ghostValid", true);
            Call(bm, "TryBuild");
        }
        var placed = UnityEngine.Object.FindObjectsByType<PlacedTower>(FindObjectsSortMode.None);
        Debug.Log($"[Smoke] built {placed.Length}: {string.Join(", ", placed.Select(p => p.def.id + "@" + p.cell))}, gold left {GoldBank.Gold}");
    }

    static void UpgradeAndSell()
    {
        var bm = UnityEngine.Object.FindFirstObjectByType<BuildManager>();
        var cannon = UnityEngine.Object.FindObjectsByType<PlacedTower>(FindObjectsSortMode.None).First(p => p.def.id == "CannonTower");
        Call(bm, "Select", cannon);
        int before = GoldBank.Gold;
        Call(bm, "UpgradeSelected");    // not enough gold yet -> must stay level 1
        Debug.Log($"[Smoke] upgrade without gold: level {cannon.Level + 1} (gold {before})");
        GoldBank.Add(300);
        Call(bm, "UpgradeSelected");
        Call(bm, "UpgradeSelected");
        Debug.Log($"[Smoke] after 2 upgrades: level {cannon.Level + 1}, spent {cannon.spent}, gold {GoldBank.Gold}, max={cannon.IsMaxLevel}");

        var well = UnityEngine.Object.FindObjectsByType<PlacedTower>(FindObjectsSortMode.None).First(p => p.def.id == "GoldWell");
        Call(bm, "Select", well);
        int g = GoldBank.Gold;
        Call(bm, "SellSelected");
        Debug.Log($"[Smoke] sold Gold Well: +{GoldBank.Gold - g} gold, buildings left {UnityEngine.Object.FindObjectsByType<PlacedTower>(FindObjectsSortMode.None).Length - 1}");
        Call(bm, "Select", cannon);   // keep the panel open for the screenshot
    }

    static void StartDrag()
    {
        var bm = UnityEngine.Object.FindFirstObjectByType<BuildManager>();
        Call(bm, "Select", UnityEngine.Object.FindFirstObjectByType<PlacedTower>());   // panel + range ring on the shot
    }

    static void Screenshot()
    {
        var placer = UnityEngine.Object.FindFirstObjectByType<MRBoardPlacer>();
        var cam = placer.viewer.GetComponent<Camera>();
        Directory.CreateDirectory("Docs/Screenshots");
        Capture(cam, "Docs/Screenshots/SmokeTest_Build.png");

        // close-up of the selected tower with its panel and range ring
        var tower = UnityEngine.Object.FindFirstObjectByType<PlacedTower>();
        var close = new GameObject("SmokeCloseCam").AddComponent<Camera>();
        close.CopyFrom(cam);
        close.targetTexture = null;
        Vector3 c = tower.transform.position;
        close.transform.position = c + new Vector3(0.12f, 0.32f, -0.42f);
        close.transform.LookAt(c + Vector3.up * 0.06f);
        Capture(close, "Docs/Screenshots/SmokeTest_Tower.png");
        UnityEngine.Object.Destroy(close.gameObject);
        Debug.Log("[Smoke] screenshots saved");
    }

    static void Capture(Camera cam, string path)
    {
        var rt = new RenderTexture(1600, 900, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        cam.targetTexture = null;
        RenderTexture.active = null;
    }

    static void Finish()
    {
        Debug.Log($"[Smoke] DONE, errors: {errors}");
        SessionState.SetBool(Key, false);
        EditorApplication.update -= Tick;
        EditorApplication.ExitPlaymode();
        if (Application.isBatchMode) EditorApplication.Exit(errors == 0 ? 0 : 1);
    }
}
