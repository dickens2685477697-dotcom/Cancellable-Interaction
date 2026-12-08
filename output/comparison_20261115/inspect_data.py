import csv, json, sys, collections
sys.stdout.reconfigure(encoding='utf-8')
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[2]/'tools'))
from study3_trial_reader import strict_rows
from analyze_attribution_logs import analyze
root=Path(r'D:\2026.7.18PilotStudy\MagicTap2.0与动态阈值对比分析_20261025\原始数据11.15')
for p in root.rglob('*-trial-results-v2.csv'):
    d=p.parent
    print('\nSESSION',d.parent.name,d.name)
    rows=strict_rows(p)
    print('trial_count',len(rows),'categories', {k:dict(collections.Counter(r[k] for r in rows)) for k in ['ID','modeSelected','taskResult','expectedAction','triggerCondition','inTargetTimes','cancelTimes','errorTimes','errorInTimes','settingsRevision']})
    print('audit',json.dumps(analyze(d),ensure_ascii=False))
    for suffix in ['session-settings','full-settings','trial-lifecycle','attribution-entry-summary','common-motion','hand-updates','ixdl-trigger']:
        fs=list(d.glob('*-'+suffix+'.csv'))
        if not fs: continue
        try: rs=strict_rows(fs[0])
        except ValueError as e: print(str(e)); continue
        if suffix=='session-settings': print(suffix,'count',len(rs),'first',rs[0])
        elif suffix=='full-settings':
            ps=[json.loads(r['parametersJson']) for r in rs]
            print('changed_parameters',{k:list({str(p[k]) for p in ps}) for k in ps[0] if len({str(p[k]) for p in ps})>1})
        elif suffix=='trial-lifecycle': print('layouts',{r['id']:json.loads(r['targetLayoutJson']) for r in rs if r['event']=='trial_start' and r['case']=='1'})
        elif suffix=='attribution-entry-summary':
            print('entry_decision_keys',list(json.loads(rs[-1]['decisionJson'])))
            print('formal_cases',dict(collections.Counter((r['trialSequence'],r['case'],r['id'],r['outcome']) for r in rs if r['experimentStarted']=='1')))
        else: print(suffix,'count',len(rs),'columns',list(rs[0]))
    manifest=json.loads(next(d.glob('*-attribution-manifest.json')).read_text(encoding='utf-8-sig'))
    print('manifest',manifest)
