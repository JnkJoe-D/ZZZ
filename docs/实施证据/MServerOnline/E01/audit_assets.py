"""Repeatable inventory of the formal action assets used by online plans E01–E03.

Run from the client checkout: python docs/实施证据/MServerOnline/E01/audit_assets.py
Reads the Unity text assets and the existing catalog. Writes only evidence CSVs.
"""
import csv
import hashlib
import json
import re
from collections import Counter, defaultdict
from pathlib import Path


ROOT = Path.cwd()
OUT = Path(__file__).resolve().parent
ASSETS = ROOT / "Assets"
CONTENT = ASSETS / "Content/Unity/Serializations/ScriptableObjects/ActionSystem"
D04 = ASSETS / "Configs/Online/Combat"
ROLES = {
    "Ellen": "Config.asset",
    "QingYi": "Config.asset",
    "TyrfingInfested": "SourceConfigs/TyrfingInfested_Config.asset",
}
GUID = re.compile(r"guid:\s*([0-9a-f]{32})")
REF = re.compile(r"(?m)^    - rid: (-?\d+)\s*$")
NIL = {"", "-2", "-1", "0"}
COMPLETE = {"0": "Default", "10": "Stay", "20": "TransitToAction"}


def read(path):
    return path.read_text(encoding="utf-8-sig")


def relative(path):
    return path.relative_to(ROOT).as_posix()


def field(source, name, indent=None):
    prefix = " +" if indent is None else " " * indent
    match = re.search(r"(?m)^" + prefix + re.escape(name) + r":[ \t]*(.*)$", source)
    if match:
        return match[1].strip()
    return ""


def section(source, name, indent):
    spaces = " " * indent
    start = re.search(r"(?m)^" + spaces + re.escape(name) + r":[ \t]*(.*)$", source)
    if not start:
        return ""
    after = source[start.end():]
    until = re.search(r"(?m)^ {0," + str(indent) + r"}[A-Za-z_]\w*:", after)
    return start[1] + (after[:until.start()] if until else after)


def references(source):
    _, _, registry = source.partition("\n  references:\n")
    parts = REF.split(registry)
    result = {}
    for rid, body in zip(parts[1::2], parts[2::2]):
        kind = re.search(r"type: \{class: ([^,}]+)", body)
        result[rid] = (kind[1] if kind else "?", body)
    return result


def guids(source):
    return GUID.findall(source)


def refids(source):
    return re.findall(r"\brid: (-?\d+)", source)


def guid_in(source, name):
    # A wrapped Unity PPtr still puts the GUID on the property's first line
    ids = guids(field(source, name))
    return ids[0] if ids else ""


def tail_values(source):
    # Keep every serialized scalar in conditions and operations for line-level review
    return " ".join(line.strip() for line in source.splitlines() if line.strip())


def short_path(path, guid):
    return relative(path) if path else f"[missing {guid}]"


def append(rows, **values):
    rows.append(values)


def write(target, rows):
    with (OUT / target).open("w", encoding="utf-8", newline="") as stream:
        columns = dict.fromkeys(key for row in rows for key in row)
        writer = csv.DictWriter(stream, fieldnames=columns)
        writer.writeheader()
        writer.writerows(rows)


def inventory():
    file_guid = {}
    guid_file = {}
    for path in ASSETS.rglob("*.meta"):
        if "lilToon" in path.parts:
            continue
        first = path.read_bytes()[:180]
        match = re.search(rb"(?m)^guid: ([0-9a-f]{32})", first)
        if not match:
            continue
        guid = match[1].decode("ascii")
        asset = path.with_suffix("")
        if guid in guid_file:
            raise ValueError(f"Duplicate asset GUID {guid}: {guid_file[guid]} and {asset}")
        file_guid[asset] = guid
        guid_file[guid] = asset

    def asset_label(guid):
        path = guid_file.get(guid)
        if path:
            return path.stem
        return f"[missing {guid}]" if guid else ""

    allowed_action_scripts = set()
    for path in CONTENT.glob("*/Actions/*.asset"):
        allowed_action_scripts.add(guid_in(read(path), "m_Script"))
    actions = {}
    for role in ROLES:
        for path in sorted((CONTENT / role / "Actions").rglob("*.asset")):
            source = read(path)
            action_id = field(source, "ID", 2)
            if action_id:
                actions[file_guid[path]] = (role, path, int(action_id), source)

    entries = []
    role_roots = {}
    per_role_seeds = defaultdict(set)
    for role, config_name in ROLES.items():
        config = CONTENT / role / config_name
        config_text = read(config)
        prefab_guid = guid_in(config_text, "Prefab")
        prefab = guid_file[prefab_guid]
        prefab_text = read(prefab)
        root_guid = guid_in(prefab_text, "_rootAction")
        assert actions[root_guid][0] == role, (role, root_guid)
        role_roots[role] = root_guid
        per_role_seeds[role].add(root_guid)
        append(entries, role=role, entry="Prefab root", owner=relative(prefab), field="_rootAction",
               sourceGuid=prefab_guid, target=relative(actions[root_guid][1]), targetGuid=root_guid,
               actionId=actions[root_guid][2], note=f"角色配置 {relative(config)} ID {field(config_text, 'ID', 2)}")

        scanned = set()
        pending = [config]
        while pending:
            owner = pending.pop()
            if owner in scanned:
                continue
            scanned.add(owner)
            for index, line in enumerate(read(owner).splitlines(), 1):
                for guid in guids(line):
                    dependency = guid_file.get(guid)
                    if guid in actions:
                        mapped = actions[guid]
                        per_role_seeds[role].add(guid)
                        append(entries, role=role, entry="Business config reference", owner=relative(owner),
                               field=f"{index} {line.strip().split(':', 1)[0]}",
                               sourceGuid=file_guid[owner], target=relative(mapped[1]), targetGuid=guid,
                               actionId=mapped[2], note="跨角色" if role != mapped[0] else "")
                    elif dependency and dependency.suffix == ".asset" and (CONTENT / role) in dependency.parents:
                        pending.append(dependency)

    export = json.loads(read(D04 / "world-actions-v2.json"))
    expected_count = 12
    if export["characterDefinitionId"] != 1 or len(export["actions"]) != expected_count:
        raise ValueError("E01 expects the unchanged 12-action D04 Ellen package")
    manifest = json.loads(read(D04 / "world-combat-manifest.json"))
    payload_digest = hashlib.sha256((D04 / "world-actions-v2.json").read_bytes()).hexdigest()
    if manifest["sha256"] != payload_digest or manifest["actionCount"] != expected_count:
        raise ValueError("D04 combat payload no longer matches its manifest")
    published = {item["actionGuid"]: item for item in export["actions"]}
    for guid, item in published.items():
        assert guid in actions and actions[guid][0] == "Ellen" and actions[guid][2] == item["actionId"]
        assert guid_in(actions[guid][3], "actionTimelineSO") == item["timelineGuid"], item["actionId"]

    edges = defaultdict(set)
    action_rows, route_rows, clip_rows = [], [], []
    ids_per_role = Counter((role, action_id) for role, _, action_id, _ in actions.values())

    def summarize_refs(ids, registry, ancestors=frozenset()):
        parts = []
        for rid in ids:
            if rid in NIL:
                continue
            if rid in ancestors:
                parts.append(f"[recursive managed {rid}]")
                continue
            if rid not in registry:
                parts.append(f"[missing managed {rid}]")
                continue
            kind, data = registry[rid]
            if kind == "?" or "class: ," in data:
                parts.append(f"[missing managed {rid}]")
                continue
            data_start = data.partition("data:")[2]
            values = tail_values(data_start)
            children = summarize_refs(refids(data_start), registry, ancestors | {rid})
            parts.append(kind + (f" {values}" if values else "") + (f" [{children}]" if children else ""))
        return " | ".join(parts)

    for action_guid, (role, path, action_id, source) in actions.items():
        complete_guid = guid_in(source, "CompleteAction")
        complete_mode = field(source, "CompleteMode", 2)
        timeline_guid = guid_in(source, "actionTimelineSO")
        timeline = guid_file.get(timeline_guid)
        timeline_source = read(timeline) if timeline else ""
        route_set_guids = guids(section(source, "RouteSets", 2))
        closure_complete = complete_guid if complete_mode == "20" else ""
        if closure_complete:
            edges[action_guid].add(closure_complete)
        if complete_mode != "10" and not closure_complete:
            edges[action_guid].add(role_roots[role])
        transition_table = section(source, "_transitionTable", 2)
        action_row = dict(role=role, actionId=action_id, action=path.stem, actionGuid=action_guid,
                          source=relative(path), timeline=short_path(timeline, timeline_guid),
                          timelineGuid=timeline_guid,
                          timelineLoop=field(timeline_source, "isLoop", 2),
                          timelineLength=field(timeline_source, "duration", 2) or field(timeline_source, "length", 2),
                          inheritedRoutes=field(source, "InheritMode", 2),
                          completeMode=complete_mode + " " + COMPLETE.get(complete_mode, ""),
                          completeTarget=asset_label(complete_guid), completeTargetGuid=complete_guid,
                          completionFallback=asset_label(role_roots[role]) if complete_mode != "10" and not closure_complete else "",
                          routeSets=" | ".join(asset_label(guid) for guid in route_set_guids),
                          transitionTable=tail_values(transition_table),
                          duplicateIdInRole="yes" if ids_per_role[(role, action_id)] > 1 else "",
                          D04="published" if action_guid in published else "")
        action_rows.append(action_row)
        timeline_refs = references(timeline_source)
        track_groups = {}
        for group in re.split(r"(?m)^  - groupId:", section(timeline_source, "groups", 2))[1:]:
            for rid in refids(section(group, "tracks", 4)):
                track_groups[rid] = field(group, "isEnabled", 4)
        tracks = {}
        for track_id, (kind, body) in timeline_refs.items():
            if kind.endswith("Track"):
                for rid in refids(section(body, "clips", 8)):
                    tracks[rid] = (kind, field(body, "isEnabled"), field(body, "isMuted"), track_groups.get(track_id, ""))
        windows = []
        for rid, (kind, body) in timeline_refs.items():
            if not kind.endswith("Clip"):
                continue
            track, track_enabled, track_muted, group_enabled = tracks.get(rid, ("", "", "", ""))
            window = summarize_refs(refids(section(body, "routewindow", 8)), timeline_refs)
            if window and field(body, "isEnabled") == "1" and track_enabled == "1" and track_muted == "0" and group_enabled != "0":
                windows.append(window)
            register = dict(role=role, actionId=action_id, action=path.stem, actionGuid=action_guid,
                            timeline=relative(timeline), groupEnabled=group_enabled, trackType=track,
                            trackEnabled=track_enabled, trackMuted=track_muted, clipType=kind,
                            clipId=field(body, "clipId") or rid, start=field(body, "startTime"),
                            duration=field(body, "duration"), enabled=field(body, "isEnabled"),
                            animation=field(body, "animationClip").rstrip(","),
                            animationName=field(section(body, "clipRef", 8), "assetName"),
                            animationAssetPath=field(section(body, "clipRef", 8), "assetPath"),
                            animationLayer=field(body, "layer"),
                            playbackSpeed=field(body, "playbackSpeed"),
                            blendIn=field(body, "blendInDuration"), blendOut=field(body, "blendOutDuration"),
                            collisionMode=field(body, "collisionMode"), localDeltaFilter=field(body, "localDeltaFilterMode"),
                            rotationReference=field(body, "referenceDirection"), rotationMode=field(body, "rotationMode"),
                            rotationFrequency=field(body, "updateFrequency"), window=window,
                            hitEffectIds=" | ".join(re.findall(r"hitEffectId: (\d+)", body)),
                            hitShape=tail_values(section(body, "hitBoxScope", 8)),
                            hitPolicy=tail_values(section(body, "attackPolicy", 8)))
            clip_rows.append(register)

        route_owners = [(path, source)] + [(guid_file[guid], read(guid_file[guid])) for guid in route_set_guids if guid in guid_file]
        for owner, owner_text in route_owners:
            registry = references(owner_text)
            raw_routes = section(owner_text, "Routes", 2)
            routes = re.split(r"(?m)^  - Targets:", raw_routes)[1:]
            for n, route in enumerate(routes, 1):
                target_ids = refids(route.partition("\n    Priority:")[0])
                trigger_ids = refids(section(route, "TriggerStrategy", 4))
                trigger, trigger_data = registry.get(trigger_ids[0], ("", "")) if trigger_ids else ("", "")
                required_window = summarize_refs(refids(section(trigger_data, "RequiredWindow", 8)), registry)
                raw_inputs = section(trigger_data, "InputConditions", 8)
                data_in = guid_in(trigger_data, "RequiredInput")
                event = guid_in(trigger_data, "EventType")
                targets, issues = [], []
                if required_window and required_window not in windows:
                    issues.append("当前时间轴无启用同类同名窗口")
                if data_in and data_in not in guid_file:
                    issues.append("输入引用缺失")
                if event and event not in guid_file:
                    issues.append("事件引用缺失")
                for target_id in target_ids:
                    target_type, target_data = registry.get(target_id, ("", ""))
                    if target_type == "ActionRouteTarget":
                        target = guid_in(target_data, "Action")
                        target_path = guid_file.get(target)
                        if target:
                            edges[action_guid].add(target)
                        if target in actions:
                            target_role, _, target_action, _ = actions[target]
                            targets.append(f"{target_type} {target_action} {asset_label(target)} ({target})")
                            if target_role != role:
                                issues.append(f"跨角色 → {target_role}")
                        elif target_path and guid_in(read(target_path), "m_Script") in allowed_action_scripts:
                            targets.append(f"{target_type} {short_path(target_path, target)}")
                            issues.append("三角色范围外")
                        else:
                            targets.append(f"{target_type} {asset_label(target) or '[null]'}")
                            pointer = field(target_data, "Action")
                            if target:
                                issues.append("动作 GUID 无法解析")
                            elif pointer and pointer != "{fileID: 0}":
                                issues.append("动作指针只有非零 fileID")
                            else:
                                issues.append("动作显式为空")
                    elif target_type:
                        targets.append(summarize_refs([target_id], registry))
                    elif target_id not in NIL:
                        issues.append(f"目标多态引用缺失 {target_id}")
                    else:
                        targets.append("[null managed]")
                if trigger_ids and trigger_ids[0] not in registry and trigger_ids[0] not in NIL:
                    issues.append(f"触发多态引用缺失 {trigger_ids[0]}")
                append(route_rows, role=role, actionId=action_id, action=path.stem, actionGuid=action_guid,
                       routeSource="Action" if owner == path else "RouteSet", owner=relative(owner), routeIndex=n,
                       priority=field(route, "Priority", 4), arbitration=field(route, "ArbitrationTiming", 4),
                       trigger=trigger, input=asset_label(data_in), inputGuid=data_in,
                       phase=field(trigger_data, "RequiredPhase"), event=asset_label(event), eventGuid=event,
                       requiredWindow=required_window,
                       triggerDetails=tail_values(trigger_data.partition("data:")[2]),
                       inputCombine=field(trigger_data, "ConditionCombine"),
                       inputConditions=summarize_refs(refids(raw_inputs), registry) or tail_values(raw_inputs),
                       extraCombine=field(route, "ExtraConditionCombine", 4),
                       extraConditions=summarize_refs(refids(section(route, "ExtraConditions", 4)), registry),
                       commits=summarize_refs(refids(section(route, "CommitOperations", 4)), registry),
                       orderedTargets=" > ".join(targets), issues=" | ".join(issues))

    reachability = {}
    for role, seeds in per_role_seeds.items():
        pending = list(seeds)
        seen = set()
        while pending:
            guid = pending.pop()
            if guid in seen:
                continue
            seen.add(guid)
            pending.extend(edges[guid])
        reachability[role] = seen
    for row in action_rows:
        role, guid = row["role"], row["actionGuid"]
        row["reachability"] = ("Business entry" if guid in per_role_seeds[role] else
                               "Static action edge" if guid in reachability[role] else "Authored only")
        row["otherRoleClosure"] = " | ".join(source_role for source_role, seen in reachability.items()
                                            if source_role != role and guid in seen)
    write("入口清单.csv", entries)
    write("动作清单.csv", action_rows)
    write("路由清单.csv", route_rows)
    write("片段清单.csv", clip_rows)
    d04_rows = []
    for guid, item in published.items():
        _, path, _, _ = actions[guid]
        append(d04_rows, actionId=item["actionId"], action=path.stem, actionGuid=guid,
               timelineGuid=item["timelineGuid"], animationGuid=item["animationGuid"],
               animationFileId=item["animationFileId"], loop=item["loop"], durationUs=item["durationUs"],
               completeActionId=item["completeActionId"], filter=item["localDeltaFilter"],
               routeCount=len(item["routes"]),
               transitions=json.dumps([{key: value for key, value in transition.items() if not isinstance(value, list)}
                                       for transition in item["transitions"]]),
               routes=json.dumps(item["routes"], ensure_ascii=False),
               windows=json.dumps(item["windows"], ensure_ascii=False))
    write("D04已发布动作.csv", d04_rows)
    for role in ROLES:
        found = [item for item in action_rows if item["role"] == role]
        counts = Counter(row["reachability"] for row in found)
        print(role, len(found), dict(counts), "routes", sum(item["role"] == role for item in route_rows),
              "clips", sum(item["role"] == role for item in clip_rows))
    print("D04", manifest["exporterVersion"], payload_digest, sorted(item["actionId"] for item in export["actions"]))


if __name__ == "__main__":
    inventory()
