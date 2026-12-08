"""Read-only synthesis of existing P01/P05 Trigger analysis; no raw edits."""
from pathlib import Path
import csv
import hashlib
import json
from collections import Counter, defaultdict
from statistics import mean, median

ROOT = Path(r'D:\2026.7.18PilotStudy')
SOURCE = ROOT / 'analysis_outputs/subjects1_5_trigger_48'
OUT = Path(__file__).resolve().parent
ORDER = ['pinchReleaseTrigger','pinchDwell','pinchDirection','pinchThumbSwipe',
         'dwell','dwellRelease','dwellDirection','speed','speedDwell','speedRelease',
         'speedDirection','release010','time010','direction010','contact010']

def read(path):
    with path.open(encoding='utf-8-sig', newline='') as f:
        return list(csv.DictReader(f))

rows = read(SOURCE / 'combined_48_trial_metrics.csv')
assert len(rows) == 1440
assert Counter(r['subject_id'] for r in rows) == {'1':720, '5':720}
assert len(set((r['subject_id'],r['run_id'],r['case']) for r in rows)) == 1440
assert set(r['technique'] for r in rows) == set(ORDER)
assert set(Counter((r['subject_id'],r['technique'],r['id_level']) for r in rows).values()) == {16}

source_checks = []
for (subject, run), group in __import__('itertools').groupby(
        sorted(rows,key=lambda r:(r['subject_id'],r['run_id'])),
        key=lambda r:(r['subject_id'],r['run_id'])):
    selected = list(group)
    path = ROOT / subject / 'Trigger' / run / f'{run}-time.csv'
    with path.open(encoding='utf-8-sig',newline='') as f:
        raw = list(csv.reader(f))[1:]
    raw = [r for r in raw if r and any(v.strip() for v in r)]
    expected = Counter(tuple(json.loads(r['raw_row_json'])) for r in selected)
    actual = Counter(tuple(r) for r in raw)
    assert not (expected-actual), str(path)
    source_checks.append({'subject':subject,'run':run,'raw_rows':len(raw),
                          'selected_rows':len(selected),'sha256':hashlib.sha256(path.read_bytes()).hexdigest(),
                          'raw_rows_match':True})

for r in rows:
    r['is_start_ball'] = r['is_start_ball'] == 'True'
    r['trigger_failed'] = r['trigger_failed'] == 'True'
    r['in_target_times'] = int(r['in_target_times'])
    assert r['trigger_failed'] == (r['in_target_times'] > 1)
    for field in ['used_time_s','trigger_time_s','movement_distance_m']:
        r[field] = float(r[field])
        assert r[field] >= 0

formal = [r for r in rows if not r['is_start_ball']]
assert len(formal) == 1350
assert sum(r['trigger_failed'] for r in rows) == 338
assert sum(r['trigger_failed'] for r in formal) == 317
assert set(Counter((r['subject_id'],r['technique'],r['id_level']) for r in formal).values()) == {15}

def stats(group):
    return {'n':len(group),'multi_entry_n':sum(r['trigger_failed'] for r in group),
            'multi_entry_pct':100*mean(r['trigger_failed'] for r in group),
            'entries_mean':mean(r['in_target_times'] for r in group),
            'completion_mean_s':mean(r['used_time_s'] for r in group),
            'completion_median_s':median(r['used_time_s'] for r in group),
            'last_entry_trigger_mean_ms':1000*mean(r['trigger_time_s'] for r in group),
            'last_entry_trigger_median_ms':1000*median(r['trigger_time_s'] for r in group),
            'distance_mean_m':mean(r['movement_distance_m'] for r in group)}

results = {'method':'Existing cleaned rows, formal excludes starting balls. Equal subject and ID counts; no new inferential tests.',
           'source':str(SOURCE),'source_sha256':hashlib.sha256((SOURCE/'combined_48_trial_metrics.csv').read_bytes()).hexdigest(),
           'raw_source_checks':source_checks,'overall_48':stats(rows),'overall_45':stats(formal),
           'techniques':{},'ids':{},'participant_ids':{},'pairs':{}}
for t in ORDER:
    g = [r for r in formal if r['technique'] == t]
    results['techniques'][t] = {'formal':stats(g),
        'raw48':stats([r for r in rows if r['technique']==t]),
        'subjects':{s:stats([r for r in g if r['subject_id']==s]) for s in ['1','5']},
        'ids':{i:stats([r for r in g if r['id_level']==i]) for i in ['L-ID','M-ID','H-ID']}}
for i in ['L-ID','M-ID','H-ID']:
    results['ids'][i] = stats([r for r in formal if r['id_level']==i])
    for s in ['1','5']:
        results['participant_ids'][f'P{s}-{i}'] = stats([r for r in formal if r['id_level']==i and r['subject_id']==s])
for a,b in [('pinchReleaseTrigger','pinchDirection'),('dwell','dwellDirection'),
            ('speed','speedDirection'),('release010','direction010')]:
    results['pairs'][f'{a} -> {b}'] = {
        s:{key:results['techniques'][b]['subjects'][s][key]-results['techniques'][a]['subjects'][s][key]
           for key in ['multi_entry_pct','completion_mean_s','last_entry_trigger_mean_ms']}
        for s in ['1','5']}

# Validate the pre-existing per-participant cells independently of the new aggregation.
for old in read(SOURCE/'subject_48_technique_metrics.csv'):
    g = [r for r in rows if r['subject_id']==old['subject_id'] and r['technique']==old['technique'] and r['id_level']==old['id_level']]
    assert sum(r['trigger_failed'] for r in g) == int(old['raw_48_failure_n'])
    assert abs(mean(r['trigger_time_s'] for r in g)-float(old['trigger_time_mean_48_s'])) < 0.000002
    assert abs(sum(r['used_time_s'] for r in g)-float(old['task_completion_time_48_s'])) < 0.00002

lines = ['|日志技术名|多次入球 n/90|比例|P01 / P05|每次完成均值 s|末次入球→触发均值 ms|含起始球的比例 n/96|',
         '|---|---:|---:|---:|---:|---:|---:|']
for t in ORDER:
    v = results['techniques'][t]; f = v['formal']; a=v['raw48']
    lines.append(f"|{t}|{f['multi_entry_n']}/90|{f['multi_entry_pct']:.1f}%|{v['subjects']['1']['multi_entry_pct']:.1f}% / {v['subjects']['5']['multi_entry_pct']:.1f}%|{f['completion_mean_s']:.3f}|{f['last_entry_trigger_mean_ms']:.0f}|{a['multi_entry_n']}/96 ({a['multi_entry_pct']:.1f}%)|")
(OUT/'evidence_metrics.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),encoding='utf-8')
(OUT/'fifteen_techniques_table.md').write_text('\n'.join(lines)+'\n',encoding='utf-8')
print('\n'.join(lines))
print(json.dumps({'ids':results['ids'],'participant_ids':results['participant_ids'],'pairs':results['pairs'],
                  'verification':f'{len(source_checks)} raw sessions matched; 90 cells matched existing summaries'},ensure_ascii=False,indent=2))
