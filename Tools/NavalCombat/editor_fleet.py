"""One fresh, human/LLM-authored decision per invocation through Unity Editor Pipeline."""
import json
import math
from pathlib import Path
import subprocess
import sys
import time
import unicodedata
from collections import Counter
from tempfile import NamedTemporaryFile

tools = Path(__file__).resolve().parent


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def key(name):
    return ''.join(c for c in unicodedata.normalize('NFKD', name.lower()) if c.isalnum())


def pipeline(folder, request):
    (folder/'decision.json').write_text(json.dumps(request), encoding='utf-8')
    script = (tools/'EditorFleetTurn.cs').read_text(encoding='utf-8').replace(
        '__FOLDER__', json.dumps(str(folder)))
    with NamedTemporaryFile(dir=folder, mode='w', encoding='utf-8', suffix='.cs', delete=False) as f:
        f.write(script)
    try:
        proc = subprocess.run(['unity', 'command', 'script', 'eval', '--caller', 'plugin', '--skill',
                               'unity-pipeline', '--format', 'json', '--timeout', '55', '--file', f.name],
                              cwd=tools.parent.parent, text=True, encoding='utf8', capture_output=True, timeout=80)
    finally:
        Path(f.name).unlink(missing_ok=True)
    raw = proc.stdout.strip()
    if proc.returncode or not raw.startswith('{'):
        raise ValueError((raw+' '+proc.stderr)[:950])
    result = json.JSONDecoder().raw_decode(raw)[0]
    if 'error' in result or 'errorCode' in result:
        raise ValueError(json.dumps(result, ensure_ascii=False)[:950])
    return result


def match(table, token):
    choices = [t for t in table if key(t['name']) == key(token) or t['id'] == token]
    if not choices and len(token) >= 3:
        choices = [t for t in table if key(t['name']).startswith(key(token))]
    if len(choices) != 1:
        raise ValueError(f"Unknown/ambiguous {token}: {[t['name'] for t in choices]}")
    return choices[0]['id']


def parse(view, commands):
    own = [x['track'] for x in view['friendly']]
    foes = [x['track'] for x in view['contacts']]
    orders, formation = [], None
    if commands.strip().lower() == 'hold':
        return orders, formation
    for part in commands.split(';'):
        cmd, ships, *a = part.split()
        cmd = cmd.upper()
        ids = [match(own, t) for t in ships.split(',')]
        count = dict(C=(2,), F=(1, 2), R=(3, 4), S=(1,), A=(1,), U=(0,), P=(1,), M=(2,),
                     LINE=(1,), DETACH=(1,), REGROUP=(3,))
        if len(a) not in count.get(cmd, ()):
            raise ValueError('Check the arguments of '+part)
        if cmd in ('LINE','DETACH','REGROUP'):
            if formation:
                raise ValueError("One formation action per turn")
            formation = dict(action=dict(LINE="DeployLine",DETACH="Detach",REGROUP="Regroup")[cmd],
                             shipIds=ids, spacingYards=float(a[0]))
            if cmd == 'REGROUP':
                formation.update(minimumKnots=float(a[1]), damageLimitPercent=float(a[2]))
            continue
        order = {}
        if cmd == 'C':
            order.update(kind='Course', heading=float(a[0]), knots=float(a[1]))
        if cmd in ('F','R','S'):
            order.update(kind=dict(F='Follow',R='Relative',S='Screen')[cmd], targetId=match(own, a[0]))
            if len(a)>1:
                order.update(yards=float(a[1]))
            if cmd=='R':
                if len(a)==4 and a[3].lower()!='abs':
                    raise ValueError('The optional fourth argument must be abs')
                order.update(bearing=float(a[2]), absolute=len(a)==4)
        if cmd in ('A','M'):
            order.update(kind='AttackConstraint' if cmd=='A' else 'ManualBattery', targetId=match(foes,a[0]))
            if cmd=='M':
                order.update(battery=int(a[1]))
        if cmd=='P':
            order.update(kind='FireDoctrine', doctrine=a[0].title())
        if cmd=='U':
            order.update(kind='ClearConstraint')
        orders.extend(dict(shipId=i,**order) for i in ids)
    return orders, formation


def xy(t):
    return (t['longitude']-5.6)*66.2, (t['latitude']-57.08)*121.55


def summarize(x, prev):
    v, report = x['situation'], x['report']
    own, enemy = v['friendly'], v['contacts']
    heavy = {'BB','BC','B'}
    mine = {r['track']['id'] for r in own+(prev or v)['friendly']}
    names = {r['track']['id']:r['track']['name'] for group in [prev or v,v] for r in group['friendly']+group['contacts']}
    name = lambda i: names.get(i, '?')
    def line(r):
        t=r['track']
        e,n=xy(t)
        return f"{t['name']}({e:.1f},{n:.1f}){t['heading']:.0f}/{t['knots']:.0f}"
    def distance(a,b):
        return math.dist(xy(a['track']),xy(b['track']))
    def mobile(r):
        return r['track']['knots']>3
    leads=[r for r in own if r['leader'] and r['track']['type'] in heavy and r['state']=='Operational']
    caps=[r for r in enemy if r['track']['type'] in heavy]
    dd=[r for r in enemy if r['track']['type']=='DD' and mobile(r)]
    print(v['time'][11:16], v['phase'], 'own',len(own),'visible',dict(Counter(t['track']['type'] for t in enemy)),
          'memory',len(x['memory']), 'gaps',len(x['review']['stragglers']),'piles',len(x['review']['concentration']))
    print('Leads:', ' '.join(line(r)+(f">{r['orderedHeading']:.0f}/{r['orderedKnots']:.0f}" if
        abs(r['orderedHeading']-r['track']['heading'])>=3 or abs(r['orderedKnots']-r['track']['knots'])>=1.5 else '') for r in leads[:14]))
    for label,targets in [('Heavy',[r for r in caps if mobile(r)] or caps),('DD',dd)]:
        if not targets or not leads: continue
        pairs=sorted(((distance(a,b),a,b) for a in leads for b in targets),key=lambda z:z[0])
        d,a,b=pairs[0]
        print(label, 'nearest', line(b),f"{d:.1f} from",name(a['track']['id']),
              'span', ' '.join(line(r) for r in [min(targets,key=lambda t:xy(t['track'])[0]),max(targets,key=lambda t:xy(t['track'])[0])] if r!=b))
    if not report: return
    shots=report['gunfire']
    hits=sum(g['hits'] for g in shots if g['shooterId'] in mine)
    taken=sum(g['hits'] for g in shots if g['targetId'] in mine)
    launches=report['torpedoes']
    def launched(us):return sum(g['count'] for g in launches if (g['shooterId'] in mine)==us)
    changes=report['friendlyChanges']
    lost=[name(g['id']) for g in changes if g['mapState']=='Destroyed']
    hits_by_ship=Counter()
    for g in shots:
        if g['shooterId'] in mine and g['hits']: hits_by_ship[name(g['targetId'])]+=g['hits']
    print('Observed hits out/in',hits,taken,hits_by_ship.most_common(3),'torps launched out/in',launched(True),launched(False),
          'torp hits taken',sum(g['torpedoHits'] for g in changes),'lost',','.join(lost) or '-')
    changes.sort(key=lambda g:g['damageBefore']-g['damageAfter'])
    print('Damage', ' '.join(f"{name(g['id'])} +{g['damageAfter']-g['damageBefore']:.1f}={g['damageAfter']:.0f}%"+(
        '' if g['state']=='Operational' else '/'+g['state']) for g in changes[:6]))


def main():
    sys.stdout.reconfigure(encoding='utf8')
    folder=Path(sys.argv[1]).resolve()
    side=read(folder/'seat.json')['side']
    action=sys.argv[2]
    packet=folder/'snapshot.json'
    if action=='read':
        pipeline(folder,dict(side=side))
    x=read(packet)
    v=x['situation']
    prev=None
    if action not in ('show','read','wait'):
        if len(sys.argv) not in (5,6) or v['time'][11:16].replace(':','')!=action or not v['ordersOpen']:
            raise ValueError("Check the time and arguments. Use show for your current view.")
        commands,intent=sys.argv[3:5]
        if len(intent.strip())<16:
            raise ValueError("Supply a brief decision note including the observation and purpose")
        orders,formation=parse(v, commands)
        preview=len(sys.argv)==6
        if preview and sys.argv[5]!='check':raise ValueError('Unexpected argument')
        result=pipeline(folder,dict(side=side,at=v['time'],intent=intent,orders=orders,formation=formation,preview=preview))
        print(result,flush=True)
        if preview or not result.get('committed'):return
        prev=v
    if prev or action=='wait':
        if not prev:
            last=(folder/'turns.jsonl').read_text(encoding='utf8').splitlines()[-1]
            prev=json.loads(last)['situation']
        until=time.monotonic()+120
        while time.monotonic()<until:
            err=folder/'watch-error.txt'
            if err.exists():raise ValueError(err.read_text(encoding='utf-8-sig'))
            if packet.exists():
                try:x=read(packet)
                except FileNotFoundError: continue
                if x['situation']['time']!=prev['time'] or x['situation']['phase']=='Ended':break
            time.sleep(.25)
        else:
            print('Still waiting. Use wait without resubmitting.')
            return
    if x['situation']['phase']=='Ended':
        (folder/'final.json').write_text(json.dumps(x),encoding='utf8')
    summarize(x,prev)


if __name__=='__main__':
    try: main()
    except (ValueError,KeyError,IndexError,OSError) as e:
        print('ERROR',e)
        sys.exit(1)
