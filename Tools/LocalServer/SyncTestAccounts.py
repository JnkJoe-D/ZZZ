"""从联机测试账号唯一维护文件生成当前用户的本机登录配置，不输出密码。"""
import json
import os
from pathlib import Path

source = Path(__file__).resolve().parents[2] / ".tmp" / "联机测试账号.txt"
target = Path(os.environ["LOCALAPPDATA"]) / "ZZZ" / "OnlineTestAccounts.json"
entries = {}
for line in source.read_text(encoding="utf-8-sig").splitlines():
    fields = line.split("\t")
    if len(fields) != 4 or fields[0] not in ("A", "B"):
        continue
    slot, _, username, password = fields
    if username.strip() and password:
        entries[slot] = dict(slot=slot, username=username.strip(), password=password)
if len(entries) != 2 or entries["A"]["username"] == entries["B"]["username"]:
    raise SystemExit("账号文件缺少有效的 A、B 测试行，未覆盖现有配置。")
target.parent.mkdir(exist_ok=True, parents=True)
pending = target.with_suffix(".tmp")
pending.write_text(json.dumps({"accounts": [entries["A"], entries["B"]]}, ensure_ascii=False, indent=2),
                   encoding="utf-8")
pending.replace(target)
print("已同步 A、B 两个本机联调账号。")
