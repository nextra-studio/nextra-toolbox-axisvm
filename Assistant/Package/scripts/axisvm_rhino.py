"""Rhino model for AxisVM: args {call: status|help|read|tag|clear|library|catalog|check|send|load|results, ...} - see workflow axisvm-toolbox"""
# installed by Nextra Toolbox for AxisVM; a newer version replaces this file. Copy it under another name to change it.
# Runs inside Rhino (nextra.rhinogh: run {lib:"axisvm_rhino", args:{call:"help"}}). Needs the plug-in Nextra-AxisRhinoImport.
#   status                                 -> units, tagged elements, link file, results file, library
#   help {about?}                          -> the calls, one call, or what a type can have: help {about:"Beam"}
#   read {ids|select, limit?}              -> objects with their attributes; select: selected, tagged, a layer, a type
#   tag {ids|select, set?, loads?}         -> set {"Type":"Beam","Section":"IPE300","Material":"S355"}, loads [{"case":"Live","q":[0,0,-5]}]
#   library {load_cases?, combinations?}   -> names of this file; combinations [{"name":"ULS 1","type":"ULS","terms":{"Dead":1.35}}]
#   catalog {words}                        -> exact names of AxisVM materials and sections
#   check                                  -> what is wrong or doubtful, before sending
#   send {file?} / load {file?, delete?}   -> to and from AxisVM through the .axlink.json file
#   results {kind?, case?, value?, ids?}   -> results by Rhino object, after results_to_rhino in AxisVM
import json

import System


def _api():
    for a in System.AppDomain.CurrentDomain.GetAssemblies():
        if a.GetName().Name.startswith("AxisBridge"):
            t = a.GetType("AxisBridge.Api.AxApi")
            if t is not None:
                return t
    return None


a = dict(args or {})  # noqa: F821  (the host gives args)
call = str(a.pop("call", "status"))
if a.get("ids"):   # the short handles of nextra.rhinogh (r12) stand for objects too
    def _id(x):
        try:
            return str(h(str(x)).Id) if str(x)[:1] == "r" and str(x)[1:].isdigit() else str(x)  # noqa: F821
        except Exception:
            return str(x)
    a["ids"] = [_id(x) for x in (a["ids"] if isinstance(a["ids"], (list, tuple)) else [a["ids"]])]
api = _api()
if api is None:
    import Rhino
    Rhino.PlugIns.PlugIn.LoadPlugIn(System.Guid("6D89F8F1-4E6E-45E9-91B2-74E08B3D1B4C"))   # only loads it, runs nothing
    api = _api()
if api is None:
    out = ("ERROR The Rhino plug-in Nextra-AxisRhinoImport is missing, or older than these scripts. Install or update it with "
           "the Rhino command PackageManager, or from https://nextra.studio/tools/axisvm-toolbox, then start Rhino again.")
else:
    out = str(api.GetMethod("Call").Invoke(None, System.Array[System.Object]([call, json.dumps(a)])))
print(out)
