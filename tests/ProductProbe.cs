using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace VRCQ.Editor
{
    // Copy into the package's Editor folder of a disposable project, with a manifest at Assets/Product.vrcq.json.
    public static class ProductProbe
    {
        public static void Check()
        {
            const string path = "Assets/Product.vrcq.json", target = "Assets/Product.vrcq.asset";
            void Require(bool ok, string what) { if (!ok) throw new Exception("VRCQ PRODUCT FAIL " + what); }
            var source = JObject.Parse(File.ReadAllText(path));
            var asset = VRCQProduct.Export(path);
            Require(AssetDatabase.GetAssetPath(asset) == target, "path");
            Require(asset.CalcTotalCost() == 0, "synced bits");
            string[] Names() => asset.parameters.Select(p => p.name).ToArray();
            Require(Names().Length > 1 && Names().All(n => n.Length <= 240), "names");
            Require(JToken.DeepEquals(VRCQProduct.Decode(Names()), source), "round trip");
            string guid = AssetDatabase.AssetPathToGUID(target);
            var before = Names();
            VRCQProduct.Update(path);
            Require(before.SequenceEqual(Names()), "unchanged");

            source["name"] = "Renamed";
            File.WriteAllText(path, source.ToString());
            VRCQProduct.Update(path);
            Require((string)VRCQProduct.Decode(Names())["name"] == "Renamed", "update");
            Require(AssetDatabase.AssetPathToGUID(target) == guid, "GUID");
            source["avatar"] = "avtr_00000000-0000-4000-8000-000000000001";
            File.WriteAllText(path, source.ToString());
            bool rejected = false;
            try { VRCQProduct.Export(path); } catch (InvalidDataException) { rejected = true; }
            Require(rejected, "avatar ID");
            Debug.Log("VRCQ PRODUCT PASS export, round trip, update, avatar ID");
        }
    }
}
