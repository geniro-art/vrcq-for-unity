// Copy tests/Editor into Assets/Editor of a disposable project with MA and VRCFury.
// The SDK preprocesses a synthetic avatar. No SDK build, upload or user export is requested.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using com.vrcfury.api;
using nadena.dev.modular_avatar.core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using VRC.Core;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDKBase.Editor.BuildPipeline;
using Control = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control;

public static class ExpressionProbe
{
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;

    public static void Check()
    {
        var avatar = new GameObject("SyntheticVRCQ");
        avatar.AddComponent<Animator>();
        var descriptor = avatar.AddComponent<VRCAvatarDescriptor>();
        if (!avatar.GetComponent<PipelineManager>()) avatar.AddComponent<PipelineManager>();
        descriptor.customExpressions = true;
        descriptor.expressionParameters = ScriptableObject.CreateInstance<VRCExpressionParameters>();
        descriptor.expressionParameters.parameters = Array.Empty<VRCExpressionParameters.Parameter>();
        descriptor.expressionsMenu = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
        descriptor.expressionsMenu.controls = new List<Control>();

        var ma = new GameObject("MA");
        ma.transform.SetParent(avatar.transform);
        var menu = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
        menu.controls = new List<Control> {
            new Control {
                name = "MA test", type = Control.ControlType.Toggle, value = 7,
                parameter = new Control.Parameter { name = "LocalMode" }
            }
        };
        ma.AddComponent<ModularAvatarMenuInstaller>().menuToAppend = menu;
        ma.AddComponent<ModularAvatarParameters>().parameters.Add(new ParameterConfig {
            nameOrPrefix = "LocalMode", remapTo = "FinalMode", syncType = ParameterSyncType.Int
        });
        var fury = new GameObject("VRCFury");
        fury.transform.SetParent(avatar.transform);
        FuryComponents.CreateToggle(fury).SetMenuPath("Effects/Fury test");

        // Simulate the build-start event, then let the SDK discover and order actual callbacks.
        var upload = Type.GetType("VRCQ.Editor.VRCQUpload, VRCQ.Editor", true);
        upload.GetMethod("Capture", PrivateStatic).Invoke(null, new object[] { null, avatar });
        if (!VRCBuildPipelineCallbacks.OnPreprocessAvatar(avatar))
            throw new Exception("Avatar preprocessing failed");
        var names = descriptor.expressionParameters.parameters.Select(p => p.name)
            .Where(name => name.StartsWith("VRCQ_M1_", StringComparison.Ordinal)).OrderBy(name => name, StringComparer.Ordinal);
        var text = string.Concat(names.Select(name => name.Substring(18))).Replace('-', '+').Replace('_', '/');
        using var bytes = new MemoryStream(Convert.FromBase64String(text.PadRight((text.Length + 3) / 4 * 4, '=')));
        using var gzip = new GZipStream(bytes, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        var data = (JObject)JObject.Parse(reader.ReadToEnd())["expressions"];
        if (data == null) throw new Exception("Missing menu");
        var root = data["menus"][0];
        var toggle = root.Single(c => (string)c["label"] == "MA test");
        var effects = root.Single(c => (string)c["label"] == "Effects");
        var nested = data["menus"][(int)effects["menu"]].Single(c => (string)c["label"] == "Fury test");
        if ((string)toggle["parameter"] != "FinalMode" || (int)toggle["value"] != 7 ||
            (string)data["types"]["FinalMode"] != "Int" || (string)effects["kind"] != "SubMenu" ||
            (string)nested["kind"] != "Toggle" || (string)data["types"][(string)nested["parameter"]] != "Bool")
            throw new Exception("Processed menu or parameter mismatch: " + data);

        // Save under Library to exercise the exporter without touching LocalAppData.
        const string id = "avtr_00000000-0000-4000-8000-000000000001";
        var exporter = Type.GetType("VRCQ.Editor.ExpressionExport, VRCQ.Editor", true);
        exporter.GetMethod("Save", PrivateStatic).Invoke(null, new object[] { "Library/VRCQProbe", id, data });
        var saved = JObject.Parse(File.ReadAllText("Library/VRCQProbe/Expressions/" + id + ".json"));
        if ((string)saved["avatar"] != id || !JToken.DeepEquals(data["menus"], saved["menus"]))
            throw new Exception("Saved menu mismatch");
        Debug.Log("VRCQ PROBE PASS");
    }
}
