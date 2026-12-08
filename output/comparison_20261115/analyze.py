"""Read-only raw-log analysis. Every formal trial and entry is retained."""
import csv, json, sys, collections, hashlib
from pathlib import Path
import numpy as np
sys.stdout.reconfigure(encoding='utf-8')
BASE=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(BASE/'tools'))
from study3_trial_reader import strict_rows
from analyze_attribution_logs import analyze as audit
ROOT=Path(r'D:\2026.7.18PilotStudy\MagicTap2.0与动态阈值对比分析_20261025\原始数据11.15')
OUT=ROOT.parent/'分析结果_20261115'
OUT.mkdir(exist_ok=True)
def truth(x): return str(x).lower() in ('true','1')
def stats(a):
    a=np.asarray(a,dtype=float)
    return dict(n=len(a),mean=float(a.mean()),median=float(np.median(a)),sd=float(a.std(ddof=1)) if len(a)>1 else None,min=float(a.min()),p25=float(np.percentile(a,25)),p75=float(np.percentile(a,75)),p95=float(np.percentile(a,95)),max=float(a.max())) if len(a) else None
def read(d,s): return strict_rows(next(d.glob('*-'+s+'.csv')))
def writecsv(name,rows):
    with (OUT/name).open('w',encoding='utf-8-sig',newline='') as f:
        w=csv.DictWriter(f,fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
alltrials=[]; report={}; settings={}; layouts={}; sources=[]; samples={}
for path in ROOT.rglob('*-trial-results-v2.csv'):
    d=path.parent; mode=read(d,'trial-results-v2')[0]['modeSelected']
    tr=read(d,'trial-results-v2'); ev=read(d,'attribution-events'); en=[r for r in read(d,'attribution-entry-summary') if truth(r['experimentStarted'])]
    lc=read(d,'trial-lifecycle'); starts={r['trialSequence']:r for r in lc if r['event']=='trial_start'};ends={r['trialSequence']:r for r in lc if r['event']=='trial_end'}
    ss=read(d,'session-settings'); fs=read(d,'full-settings'); settings[mode]=[json.loads(r['parametersJson']) for r in fs]
    layouts[mode]=[json.loads(r['targetLayoutJson']) for r in starts.values()]
    r=report[mode]={'session':d.name,'audit':audit(d),'settings':ss[0],'csv_shape_issues':[],'files':[]}
    for p in sorted(d.iterdir()):
        sources.append({'path':str(p),'sha256':hashlib.sha256(p.read_bytes()).hexdigest(),'bytes':p.stat().st_size})
        if p.suffix=='.csv' and not p.name.endswith('-time.csv'):
            try: nr=len(strict_rows(p));r['files'].append({'file':p.name,'rows':nr})
            except ValueError as e:r['csv_shape_issues'].append(str(e))
    for row in tr:
        seq=row['trialSequence']; es=sorted([e for e in en if e['trialSequence']==seq],key=lambda e:int(e['entrySequence']))
        assert len([e for e in es if e['outcome']=='trigger'])==1
        entryids={e['entrySequence'] for e in es}
        es0=sorted([e for e in ev if e['event']=='entry' and e['entrySequence'] in entryids],key=lambda e:int(e['entrySequence']))
        assert len(es0)==len(es)
        successful=next(e for e in es if e['outcome']=='trigger')
        first=es0[0];tstart=starts[seq];tend=ends[seq]
        dec=json.loads(successful['decisionJson']);layout=json.loads(tstart['targetLayoutJson'])
        x={'mode':mode,'session':d.name,'trial':int(seq),'case':int(row['Case']),'id':int(row['ID']),'target':int(row['ballIndex']),
           'target_diameter_m':layout['targetDiameter'],'ring_radius_m':layout['ringRadius'],
           'used_time_s':float(row['usedTime']),'final_entry_trigger_s':float(row['triggerTime']),
           'first_entry_to_trigger_s':float(successful['time'])-float(first['time']),
           'first_entry_to_trigger_realtime_s':float(successful['realtime'])-float(first['realtime']),
           'before_first_entry_s':float(first['time'])-float(tstart['time']),
           'lifecycle_duration_s':float(tend['time'])-float(tstart['time']),
           'entry_count':len(es),'first_entry_success':es[0]['outcome']=='trigger','failed_entries':sum(e['outcome']!='trigger' for e in es),
           'legacy_inTargetTimes':int(row['inTargetTimes']),'legacy_cancelTimes':int(row['cancelTimes']),
           'errorTimes':int(row['errorTimes']),'errorInTimes':int(row['errorInTimes']),
           'trigger_condition':row['triggerCondition'],'trigger_speed':float(row['triggerSpeed']) if row['triggerSpeed']!='NA' else None,
           'previous_speed':float(row['previousSpeed']) if row['previousSpeed']!='NA' else None,
           'trigger_acceleration':float(row['triggerAcceleration']) if row['triggerAcceleration']!='NA' else None,
           'speed_threshold':float(row['speedThreshold']) if row['speedThreshold']!='NA' else None,
           'tip_inside_snapshot':dec['tipInside'],'distal_inside_snapshot':dec['distalInside'],
           'snapshot_motion_dt_s':dec['motionDt'],'snapshot_motion_sequence':dec['motionSequence'],
           'snapshot_tip_sphere_inside':float(np.linalg.norm(np.array(dec['index'])-np.array(dec['sphereCenter'])))<=dec['sphereRadius'],
           'snapshot_tip_sphere_distance_m':float(np.linalg.norm(np.array(dec['index'])-np.array(dec['sphereCenter']))),
           'sphere_radius_m':dec['sphereRadius']}
        alltrials.append(x)
    mt=[x for x in alltrials if x['mode']==mode]
    r['overall']={'trials':len(mt),'first_entry_successes':sum(x['first_entry_success'] for x in mt),'entries':len(en),'failed_entries':sum(x['failed_entries'] for x in mt),
                  'trigger_conditions':dict(collections.Counter(x['trigger_condition'] for x in mt)),
                  'errors':sum(x['errorTimes'] for x in mt),
                  'entry_counter_mismatches':[x['trial'] for x in mt if x['legacy_inTargetTimes']!=x['entry_count']],
                  'cancel_counter_mismatches':[x['trial'] for x in mt if x['legacy_cancelTimes']!=x['failed_entries']]}
    metrics=['used_time_s','final_entry_trigger_s','first_entry_to_trigger_s','before_first_entry_s','trigger_speed','trigger_acceleration','speed_threshold']
    for k in metrics:r['overall'][k]=stats([x[k] for x in mt if x[k] is not None])
    r['by_id']={}
    for ident in (1,2,3):
        a=[x for x in mt if x['id']==ident]
        r['by_id'][ident]={'n':len(a),'diameter_m':a[0]['target_diameter_m'],'radius_m':a[0]['ring_radius_m'],'first_entry_successes':sum(x['first_entry_success'] for x in a),'failed_entries':sum(x['failed_entries'] for x in a),**{k:stats([x[k] for x in a if x[k] is not None]) for k in metrics}}
    r['time_reconciliation']={'max_abs_used_minus_lifecycle_s':max(abs(x['used_time_s']-x['lifecycle_duration_s']) for x in mt),
           'max_abs_final_entry_trigger_minus_entry_elapsed_s':max(abs(float(t['triggerTime'])-float(next(e for e in en if e['trialSequence']==t['trialSequence'] and e['outcome']=='trigger')['entryElapsedSeconds'])) for t in tr)}
    r['contact_snapshot']={'tip_outside_aabb_distal_inside':sum(not x['tip_inside_snapshot'] and x['distal_inside_snapshot'] for x in mt),'tip_outside_sphere':sum(not x['snapshot_tip_sphere_inside'] for x in mt),'note':'cached_legacy_callbacks snapshots can differ in sequence from actual shared-motion selection samples; not counterfactual causal estimates'}
    r['magic_detector_settings']=json.loads(en[0]['decisionJson'])['effectiveDetectorSettings']
    cm=list(d.glob('*-common-motion.csv'))
    if cm:
        cr=[x for x in strict_rows(cm[0]) if truth(x['experimentStarted'])]; samples[mode]=cr
        acc=[x for x in cr if truth(x['sampleAccepted']) and float(x['acceptedMotionDtSeconds'])>0]
        r['sampling']={'accepted_dt_s':stats([float(x['acceptedMotionDtSeconds']) for x in acc]),'status':dict(collections.Counter(x['sampleStatus'] for x in cr)),
                       'selected_rows':sum(truth(x['selected']) for x in cr),'sample_age_s':stats([float(x['sampleAgeSeconds']) for x in acc])}
    r['outliers']=sorted(mt,key=lambda x:x['used_time_s'],reverse=True)[:5]
report['cross_check']={'identical_trial_layouts':len({json.dumps(x,sort_keys=True) for x in layouts.values()})==1,
    'settings_differences':{k:{m:sorted({str(p[k]) for p in ps}) for m,ps in settings.items()} for k in next(iter(settings.values()))[0] if len({json.dumps(sorted({str(p[k]) for p in ps})) for ps in settings.values()})>1}}
paired=[]
for seq in range(1,49):
    xs={x['mode']:x for x in alltrials if x['trial']==seq};a=xs['ixdlDynamic'];b=xs['magicTap2'];c=xs['magicTap']
    paired.append({'trial':seq,'id':a['id'],'target':a['target'],'dynamic_minus_2_used_s':a['used_time_s']-b['used_time_s'],'dynamic_minus_2_final_entry_s':a['final_entry_trigger_s']-b['final_entry_trigger_s'],'dynamic_minus_original_used_s':a['used_time_s']-c['used_time_s']})
report['paired_descriptive']={k:stats([x[k] for x in paired]) for k in list(paired[0])[3:]}
writecsv('trial_metrics.csv',alltrials);writecsv('paired_descriptive.csv',paired)
(OUT/'analysis.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
(OUT/'source_manifest.json').write_text(json.dumps(sources,ensure_ascii=False,indent=2),encoding='utf-8')
for m in ['ixdlDynamic','magicTap2','magicTap']:
    r=report[m];print(m,json.dumps(r['overall'],ensure_ascii=False))
    print('by_id',json.dumps({i:{'used_mean':v['used_time_s']['mean'],'used_median':v['used_time_s']['median'],'last_entry_mean':v['final_entry_trigger_s']['mean'],'first_entry_mean':v['first_entry_to_trigger_s']['mean'],'first_success':v['first_entry_successes'],'failed_entries':v['failed_entries']} for i,v in r['by_id'].items()}))
    print('quality',r['time_reconciliation'],r.get('sampling'),r['contact_snapshot'],r['csv_shape_issues'])
    print('outliers', [{k:x[k] for k in ['trial','id','used_time_s','before_first_entry_s','first_entry_to_trigger_s','entry_count']} for x in r['outliers']])
print('CROSS',json.dumps(report['cross_check'],ensure_ascii=False))
