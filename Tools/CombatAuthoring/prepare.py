"""战斗制作指令的只读预检。写入正式文件由 Unity 在全部预检成功后统一执行。"""
import argparse
import hashlib
import json
import math
from pathlib import Path
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
from uuid import UUID

from workbook import Sheet

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
CONFIG = ROOT / "Configs"
DATA = ROOT / "Assets/Configs"
EXCEL = Path("Datas/#ZZZ.Skill.xlsx")
SKILL = "zzz_tbskill.json"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def unique(items):
    result = {}
    for key, value in items:
        require(key not in result, f"重复键或 ID {key}")
        result[key] = value
    return result


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"), object_pairs_hook=unique)


def fields(obj, required, optional=""):
    require(isinstance(obj, dict), "需要 JSON 对象")
    missing = set(required.split()) - obj.keys()
    extra = obj.keys() - set((required + " " + optional).split())
    require(not missing and not extra, f"缺少字段 {missing}，未知字段 {extra}")
    for key in ("id", "frame", "durationFrames", "hitEffectId", "interrupt", "buffId", "resilience", "detectIndex", "strikeIndex"):
        if key in obj:
            minimum = 0 if key in ("frame", "interrupt", "resilience", "detectIndex", "strikeIndex") else 1
            require(type(obj[key]) is int and minimum <= obj[key] <= 2147483647, f"{key} 整数无效")
    for key in ("radius", "chance", "value"):
        if key in obj:
            require(type(obj[key]) in (int, float) and math.isfinite(obj[key]) and abs(obj[key]) <= 3.4e38,
                    f"{key} 不是有效浮点数")
    if "create" in obj:
        require(type(obj["create"]) is bool, "create 必须是布尔值")
    if "name" in obj:
        require(isinstance(obj["name"], str) and obj["name"].strip(), "名称不能为空")


def enums():
    result = {}
    current = None
    for row in Sheet(CONFIG / "Datas/__enums__.xlsx").rows.values():
        if row.get("A", "").startswith("#"):
            continue
        if row.get("B"):
            current = result.setdefault(row["B"], {})
        if current is not None and row.get("H") and row.get("J"):
            current[row["H"]] = row["J"]
    return result


def entry(raw, names, buffs):
    fields(raw, "type target", "attribute value buffId reaction interrupt chance trigger element canCrit damageBonus anomalyBuildup")
    kind = raw["type"]
    required = {"Damage": {"value"}, "ModifyAttribute": {"value", "attribute"}, "ApplyBuff": {"buffId"}}
    require(kind in required and (raw.keys() & {"value", "attribute", "buffId"}) == required[kind],
            f"效果字段与类型不匹配 {raw}")
    require("buffId" not in raw or raw["buffId"] in buffs, "Buff ID 不存在")
    require(0 <= raw.get("chance", 1) <= 1, "概率超出范围")
    require(kind != "ModifyAttribute" or raw["attribute"] != "None", "缺少属性")
    if kind == "Damage":
        require(raw.get("element") not in (None, "None") and type(raw.get("canCrit")) is bool,
                "直伤须明确 element 和布尔值 canCrit")
        buildup = raw.get("anomalyBuildup", 0)
        require(type(buildup) in (float, int) and math.isfinite(buildup) and buildup >= 0 and
                (not buildup or raw["element"] in ("Ice", "Electric")), "积蓄仅可配置在冰、电直伤上")
        require(raw["value"] >= 0 and raw.get("damageBonus", 0) >= -1, "直伤倍率或增伤无效")
    else:
        require(not {"element", "canCrit", "damageBonus", "anomalyBuildup"} & raw.keys(), "非直伤不能填写伤害参数")
    trigger = raw.get("trigger", "EveryHit")
    if trigger in ("OncePerAction", "OncePerStrike"):
        require(kind == "ModifyAttribute" and raw["target"] == "Attacker", "逐击或逐动作收益只支持攻击方属性")

    def code(enum, name):
        table = names["ZZZ." + enum]
        require(name in table, f"未知枚举 {enum}.{name}")
        return int(table[name])

    return dict(EffectType=code("HitEffectType", kind), EffectTarget=code("EffectTarget", raw["target"]),
                TriggerPolicy=code("EffectTriggerPolicy", trigger), AttrId=code("AttributeId", raw.get("attribute", "None")),
                DamageElement=code("ElementType", raw.get("element", "None")), CanCrit=raw.get("canCrit", False),
                AnomalyBuildup=raw.get("anomalyBuildup", 0),
                DamageBonus=raw.get("damageBonus", 0), Value=raw.get("value", 1), BuffId=raw.get("buffId", 0), Chance=raw.get("chance", 1),
                HitReaction=code("HitReactionType", raw.get("reaction", "None")), InterruptLevel=raw.get("interrupt", 0))


def normalize(doc):
    fields(doc, "workspace action skill hitEffects clips")
    ranges = unique((r["workspace"], r) for r in load(HERE / "workspaces.json")["ranges"])
    end = 0
    for item in sorted(ranges.values(), key=lambda r: r["first"]):
        require(end < item["first"] <= item["last"] <= 2147483647, "工作区号段无效或重叠")
        end = item["last"]
    scope = ranges[doc["workspace"]]
    require(scope["workspace"] in {w["Id"] for w in load(ROOT / "ProjectSettings/Workbench/ActionDemoWorkspaces.json")["Workspaces"]},
            "工作区尚未登记")
    action = doc["action"]
    require(isinstance(action, str) and action.startswith("Assets/Content/Unity/") and action.endswith(".asset")
            and (ROOT / action).resolve().is_relative_to((ROOT / "Assets/Content/Unity").resolve())
            and (ROOT / action).is_file(), "动作资产路径无效")
    fields(doc["skill"], "id name condition cost resilience", "create")
    for key in ("condition", "cost"):
        require(isinstance(doc["skill"][key], str), f"{key} 应为 Excel 单元格文本")
    names = enums()
    buffs = {b["id"] for b in load(DATA / "zzz_tbbuff.json")}
    require(isinstance(doc["clips"], list) and doc["clips"] and isinstance(doc["hitEffects"], list), "请提供效果列表和打击片段")
    for group in doc["hitEffects"]:
        fields(group, "id name effects", "create")
        require(scope["first"] <= group["id"] <= scope["last"], f"命中 ID 超出工作区号段 {group['id']}")
        require(isinstance(group["effects"], list) and group["effects"], "命中效果组不能为空")
        require(sum(e["type"] == "Damage" and e["target"] == "Victim" for e in group["effects"]) <= 1,
                "一组只能有一个对受击者的直伤项，多段使用打击检测")
        group["effects"] = [entry(e, names, buffs) for e in group["effects"]]
    effects = unique((e["id"], e) for e in doc["hitEffects"])
    for hit in doc["clips"]:
        fields(hit, "clipId trackId frame durationFrames radius hitEffectId", "create detectIndex strikeIndex layerMask")
        for key in ("clipId", "trackId"):
            require(str(UUID(hit[key])) == hit[key], f"{key} 需要标准小写 GUID")
        require(hit["radius"] > 0, "半径必须为正")
        if hit.get("create"):
            require(type(hit.get("layerMask")) is int and 0 < hit["layerMask"] <= 2147483647
                    and hit.get("detectIndex", 0) == 0 and hit.get("strikeIndex", 0) == 0, "新片段需要显式 layerMask 且检测索引为 0")
        else:
            require("layerMask" not in hit, "更新已有片段不覆盖检测层")
    unique((c["clipId"], c) for c in doc["clips"])
    require(not effects.keys() - {c["hitEffectId"] for c in doc["clips"]}, "指令中有未绑定的效果组")
    return scope


def skill_patch(path, skill, scope):
    sheet = Sheet(path)
    header = sheet.rows[1]
    require([header.get(c) for c in "BCDEFGH"] == ["#Remark", "id", "name", "desc", "condition", "cost", "resilience"],
            "技能表列结构已改变")
    index = unique((int(r["C"]), i) for i, r in sheet.rows.items() if i > 4 and r.get("C") and not r.get("A", "").startswith("#"))
    target = index.get(skill["id"])
    values = dict(B=scope["remark"], C=skill["id"], D=skill["name"], F=skill["condition"],
                  G=skill["cost"], H=skill["resilience"])
    if target is None:
        require(skill.get("create"), "技能 ID 不存在，新增时请显式指定 create")
        target = max(sheet.rows) + 1
    else:
        row = sheet.rows[target]
        require(row.get("B") == values["B"] and row.get("D") == values["D"], "技能 ID 已被其他角色或名称使用")
    changes = {k: v for k, v in values.items() if sheet.rows.get(target, {}).get(k, "") != str(v)}
    require(not (skill.get("create") and skill["id"] in index and changes), "create 不能覆盖已有技能")
    if changes:
        sheet.patch(target, changes)
    return [f"技能表 {k}{target} {sheet.rows.get(target, {}).get(k, '')!r} → {v!r}" for k, v in changes.items()]


def stage(doc, temp):
    scope = normalize(doc)
    for directory in ("Datas", "Defines"):
        shutil.copytree(CONFIG / directory, temp / directory, ignore=shutil.ignore_patterns("~$*", "*.bak"))
    shutil.copy2(CONFIG / "luban.conf", temp)
    require(not (temp / "Datas/#ZZZ.HitEffect.xlsx").exists(), "已退役的命中表不能放回 Datas")
    original = (temp / EXCEL).read_bytes()
    doc["changes"] = skill_patch(temp / EXCEL, doc["skill"], scope)
    cmd = ["dotnet", str(CONFIG / "Tool/Luban/Luban.dll"), "-t", "all", "-d", "json", "-c", "cs-simple-json",
           "--conf", "luban.conf", "-x", "outputDataDir=data", "-x", "outputCodeDir=code"]
    proc = subprocess.run(cmd, cwd=temp, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=60)
    require(proc.returncode == 0, proc.stdout.decode("utf-8", "replace")[-2500:])
    code = ROOT / "Assets/GameClient/Generate/Luban/Config"
    for folder in [code, temp / "code"]:
        for file in folder.rglob("*.cs"):
            rel = file.relative_to(folder)
            require((code / rel).read_text(encoding="utf-8-sig") == (temp / "code" / rel).read_text(encoding="utf-8-sig"),
                    f"Luban 生成类不同，请先同步结构 {rel}")
    for file in (temp / "data").glob("*.json"):
        if file.name != SKILL:
            require(load(file) == load(DATA / file.name), f"存在其他未同步表 {file.name}")
    old = load(DATA / SKILL)
    new = load(temp / "data" / SKILL)
    old_by_id = unique((r["id"], r) for r in old)
    key = doc["skill"]["id"]
    require(key not in old_by_id or old_by_id[key]["name"] == doc["skill"]["name"], "已有技能 JSON 的名称不一致")
    require([r for r in old if r["id"] != key] == [r for r in new if r["id"] != key], "存在其他技能差异，停止导入")
    require(sum(r["id"] == key for r in new) == 1, "Luban 未导出目标技能")
    require(original == (CONFIG / EXCEL).read_bytes(), "预检时源表发生了变化，请重试")
    doc["dataChanged"] = old != new
    (temp / "plan.json").write_text(json.dumps(doc, ensure_ascii=False), encoding="utf-8")
    return new


def verify_graph(doc, skills):
    path = DATA / "Online/ActionWorld/world-action-graph.json"
    graph = load(path)
    require(graph["skills"] == skills and graph["buffs"] == load(DATA / "zzz_tbbuff.json"), "动作图中的技能或 Buff 已过期")
    groups = unique((g["id"], g["effects"]) for g in graph["hitEffects"])
    for effect in doc["hitEffects"]:
        rows = groups[effect["id"]]
        require(len(rows) == len(effect["effects"]), "效果数量不匹配")
        for expected, actual in zip(effect["effects"], rows):
            for key, value in expected.items():
                require(math.isclose(value, actual[key], rel_tol=1e-6), f"动作图效果 {effect['id']} 的 {key} 不匹配")
    def scan_refs(value):
        if isinstance(value, list):
            for item in value:
                scan_refs(item)
        elif isinstance(value, dict):
            for name, item in value.items():
                if name in ("hitEffectId", "HitEffectId") and item:
                    require(item in groups, f"图中存在未登记的命中 ID {item}")
                else:
                    scan_refs(item)

    scan_refs(graph)
    owners = graph["roles"] + ([graph["enemy"]] if graph.get("enemy") else [])
    actions = [a for owner in owners for a in owner["actions"] if a["id"] == doc["skill"]["id"]]
    require(len(actions) == 1, "动作图中目标动作缺失或重复")
    action = actions[0]
    meta = (ROOT / (doc["action"] + ".meta")).read_text(encoding="utf-8-sig")
    require("guid: " + action["guid"] in meta, "动作 GUID 与图不匹配")
    clips = unique((c["clipId"], c) for c in action["clips"] if c["type"] == "HitClip")
    for hit in doc["clips"]:
        clip = clips[hit["clipId"]]
        data = clip["data"]
        if "rounds" in data:
            row = data["rounds"][hit.get("detectIndex", 0)]
            effect = row["strikes"][hit.get("strikeIndex", 0)]["hitEffectId"]
            scope = row["hitBoxScope"]
            mask = row["hitLayerMask"]
        else:
            policy = data["attackPolicy"]
            rounds = policy["times"] if policy["detectFrequency"] else 1
            index = hit.get("detectIndex", 0)
            require(index < rounds, "旧动作图检测索引越界")
            row = policy["detects"][min(index, len(policy["detects"]) - 1)]
            count = max(1, row["multiHitCount"]) if row["hitMode"] and row["multiHitDuration"] > 0 else 1
            strike = hit.get("strikeIndex", 0)
            require(strike < count, "旧动作图命中索引越界")
            effect = row["hitEffectId"]
            if count > 1 and strike == count - 1:
                effect = row.get("lastHitEffectId") or effect
            scope, mask = data["hitBoxScope"], policy["hitLayerMask"]
        require(effect == hit["hitEffectId"] and effect in groups, "打击片段效果引用不符")
        require(math.isclose(scope["shape"]["radius"], hit["radius"], rel_tol=1e-6)
                and abs(clip["startUs"] - hit["frame"] * 1e6 / 60) <= 2
                and abs(clip["endUs"] - (hit["frame"] + hit["durationFrames"]) * 1e6 / 60) <= 2,
                "动作图打击帧或半径不符")
        if hit.get("create"):
            require(mask == hit["layerMask"], "动作图检测层不符")
    print("动作图与指令一致，SHA-256", hashlib.sha256(path.read_bytes()).hexdigest())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("instruction", type=Path)
    parser.add_argument("--verify-graph", action="store_true")
    parser.add_argument("--stage", type=Path, help="Unity 导入器使用的全新临时目录")
    args = parser.parse_args()
    doc = load(args.instruction)
    with TemporaryDirectory(prefix="zzz-combat-") as scratch:
        temp = args.stage or Path(scratch)
        if args.stage:
            temp.mkdir()
        skills = stage(doc, temp)
        print("\n".join(doc["changes"]) or "Excel 无变化")
        print("技能 JSON 需要更新" if doc["dataChanged"] else "技能 JSON 无变化")
        if args.verify_graph:
            verify_graph(doc, skills)


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        print(f"预检失败 {error}", file=sys.stderr)
        sys.exit(1)
