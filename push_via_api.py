# -*- coding: utf-8 -*-
"""Push local working tree changes to GitHub via REST API (git protocol blocked by proxy)."""
import base64, json, os, subprocess, urllib.request, urllib.error

def get_token():
    r = subprocess.run(['git', 'credential', 'fill'],
                       input='protocol=https\nhost=github.com\n\n',
                       capture_output=True, text=True)
    for line in r.stdout.splitlines():
        if line.startswith('password='):
            return line.split('=', 1)[1].strip()
    raise RuntimeError('no token')

TOKEN = get_token()
H = {'Authorization': f'Bearer {TOKEN}', 'Accept': 'application/vnd.github+json',
     'User-Agent': 'DutyIsland-push'}
API = 'https://api.github.com/repos/xauven/DutyIsland'

def req(url, method='GET', body=None):
    data = json.dumps(body, ensure_ascii=False).encode('utf-8') if body is not None else None
    rq = urllib.request.Request(url, data=data, method=method, headers=H)
    with urllib.request.urlopen(rq, timeout=90) as resp:
        return json.loads(resp.read().decode('utf-8'))

# 1. 获取 main 分支当前 HEAD 与树
ref = req(API + '/git/ref/heads/main')
base_sha = ref['object']['sha']
print('base commit:', base_sha[:10])
commit = req(API + '/git/commits/' + base_sha)
base_tree = commit['tree']['sha']

# 2. 找出本地相对 HEAD 的所有变更（含新增、修改、删除）
repo = r'D:\item\zr'
changed = subprocess.run(['git', '-C', repo, 'diff', '--name-status', 'HEAD'],
                         capture_output=True, text=True).stdout.splitlines()
untracked = subprocess.run(['git', '-C', repo, 'ls-files', '--others', '--exclude-standard'],
                           capture_output=True, text=True).stdout.splitlines()
print('changed tracked:', len(changed), 'untracked:', len(untracked))

tree_entries = []
for line in changed:
    parts = line.split('\t')
    if len(parts) < 2:
        continue
    status, path = parts[0], parts[1]
    if status.startswith('D'):
        tree_entries.append({'path': path, 'mode': '100644', 'type': 'blob', 'sha': None})
    else:
        full = os.path.join(repo, path)
        with open(full, 'rb') as f:
            content = f.read()
        blob = req(API + '/git/blobs', 'POST', {'content': base64.b64encode(content).decode('ascii'), 'encoding': 'base64'})
        tree_entries.append({'path': path, 'mode': '100644', 'type': 'blob', 'sha': blob['sha']})

for path in untracked:
    full = os.path.join(repo, path)
    if not os.path.isfile(full):
        continue
    with open(full, 'rb') as f:
        content = f.read()
    blob = req(API + '/git/blobs', 'POST', {'content': base64.b64encode(content).decode('ascii'), 'encoding': 'base64'})
    mode = '100755' if path.endswith('.sh') else '100644'
    tree_entries.append({'path': path, 'mode': mode, 'type': 'blob', 'sha': blob['sha']})

print('tree entries to write:', len(tree_entries))
if not tree_entries:
    print('nothing to push')
    raise SystemExit(0)

# 3. 创建新树
new_tree = req(API + '/git/trees', 'POST', {'base_tree': base_tree, 'tree': tree_entries})
# 4. 创建 commit
msg = 'Add Linux x64 edition (Avalonia) with autostart and self-contained build'
new_commit = req(API + '/git/commits', 'POST', {
    'message': msg, 'tree': new_tree['sha'], 'parents': [base_sha]
})
# 5. 更新 ref
req(API + '/git/refs/heads/main', 'PATCH', {'sha': new_commit['sha'], 'force': False})
print('PUSHED', new_commit['sha'][:10], new_commit['html_url'])
