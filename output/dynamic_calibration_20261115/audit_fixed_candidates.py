"""Read-only Study1 source analysis: joint fixed speed/acceleration candidates.

No inference of false-trigger/intent accuracy. Writes derived analysis only.
"""
from pathlib import Path
import hashlib
import json
import numpy as np
import pandas as pd

BASE = Path(r'D:/2026.7.18PilotStudy/Collect_kinematic_data/MagicTap_15被试完整分析_20261108')
OUT = Path(__file__).resolve().parent
source = BASE / 'run/data.csv'
mapping_path = BASE / '试次与原始数据映射.csv'
x = pd.read_csv(source)
m = pd.read_csv(mapping_path)
assert len(x) == 76324 and len(m) == 300 and m.Case.is_unique
assert m.participant.nunique() == 15 and m.groupby('participant').size().eq(20).all()
assert np.isfinite(x[['EnterTime', 'Velocity', 'Acceleration']]).all().all()
assert x[['Velocity', 'Acceleration']].ge(0).all().all()
x = x.merge(m[['Case', 'participant', 'entry_s', 'hold_complete_s', 'exit_s']], on='Case', validate='many_to_one')
x['cue_s'] = x.hold_complete_s - x.entry_s
hold = x[(x.EnterTime >= .5) & (x.EnterTime <= x.cue_s - .5)].copy()
assert len(hold) == 43494 and hold.Case.nunique() == 300

person_quantiles = []
for person, g in hold.groupby('participant'):
    row = {'participant': person, 'trials': int(g.Case.nunique()), 'rows': len(g)}
    for field in ['Velocity', 'Acceleration']:
        for q in [.5, .9, .95, .99]:
            row[f'{field}_p{int(q*100)}'] = float(g[field].quantile(q))
    person_quantiles.append(row)
pq = pd.DataFrame(person_quantiles)
prior = pd.read_csv(BASE.parent / 'MagicTap_15被试_阶段依据核验_20261112' / '固定保持窗口_各被试分布.csv')
for field, label in [('Velocity', '速度'), ('Acceleration', '加速度')]:
    for q in [50, 90, 95, 99]:
        assert np.allclose(pq[f'{field}_p{q}'], prior[f'{label}_P{q}'], atol=1e-10)

summary = []
details = []
for speed in [.02, .03, .04, .05]:
    for accel in [.375, 1., 1.5, 2.]:
        firsts = []
        for case, g in x.groupby('Case', sort=True):
            t = g.EnterTime.to_numpy()
            v = g.Velocity.to_numpy()
            a = g.Acceleration.to_numpy()
            assert t[0] == 0 and np.all(np.diff(t) > 0)
            hit = np.flatnonzero((v <= speed) & (a <= accel) & (t < g.cue_s.iloc[0]))
            time = float(t[hit[0]]) if len(hit) else np.nan
            firsts.append(time)
            details.append({'speed_threshold': speed, 'acceleration_threshold': accel, 'Case': int(case), 'participant': g.participant.iloc[0], 'first_joint_pass_ms': time*1000})
        firsts = np.asarray(firsts)
        hp = hold.assign(passes=(hold.Velocity <= speed) & (hold.Acceleration <= accel)).groupby('participant').passes.mean()
        row = {'speed_threshold': speed, 'acceleration_threshold': accel,
               'first_pass_n_before_cue': int(np.isfinite(firsts).sum()),
               'first_pass_ms_p50': float(np.nanquantile(firsts, .5)*1000),
               'first_pass_ms_p90': float(np.nanquantile(firsts, .9)*1000),
               'first_pass_ms_p95': float(np.nanquantile(firsts, .95)*1000),
               'first_pass_by_200ms': float(np.mean(firsts <= .2)),
               'first_pass_by_300ms': float(np.mean(firsts <= .3)),
               'hold_pass_fraction_person_equal': float(hp.mean()),
               'hold_pass_fraction_worst_person': float(hp.min()),
               'hold_pass_fraction_best_person': float(hp.max())}
        summary.append(row)

data = {'participants': 15, 'trials': 300, 'inside_rows': len(x), 'hold_window_rows': len(hold),
        'hold_window': '[entry + 0.5 s, hold_complete - 0.5 s]; unfiltered instructed-hold reference, no stationarity truth labels',
        'source': str(source), 'source_sha256': hashlib.sha256(source.read_bytes()).hexdigest(),
        'mapping': str(mapping_path), 'mapping_sha256': hashlib.sha256(mapping_path.read_bytes()).hexdigest(),
        'candidate_rule': 'First in-target sample before withdrawal cue with speed <= fixed speed threshold AND vector acceleration magnitude <= acceleration threshold; no persistence, no dynamic previous-speed map.',
        'limitations': ['No independent intentional-selection onset; first pass is not validated selection latency.',
                       'No unintended-contact trials; no false-trigger rate or optimal threshold claim.',
                       'Application-receipt timing, native ~72 Hz; differs from potential deployed sampling.',
                       'Study1 target membership uses collider AABB, not true sphere.',
                       'P10-P15 identities await participant records.'],
        'per_person_quantiles': person_quantiles,
        'quantile_across_people_summary': {f'{field}_p{q}': {'min': float(pq[f'{field}_p{q}'].min()), 'median': float(pq[f'{field}_p{q}'].median()), 'max': float(pq[f'{field}_p{q}'].max())} for field in ['Velocity', 'Acceleration'] for q in [95,99]},
        'fixed_joint_candidate_summary': summary,
        'verified_existing_event_window_quantiles': True}
(OUT / 'fixed_joint_candidate_audit.json').write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding='utf-8')
pd.DataFrame(details).to_csv(OUT/'fixed_joint_candidate_trials.csv', index=False, encoding='utf-8-sig', float_format='%.12g')
pd.DataFrame(summary).to_csv(OUT/'fixed_joint_candidate_summary.csv', index=False, encoding='utf-8-sig', float_format='%.12g')
print(json.dumps(data['quantile_across_people_summary'], ensure_ascii=False, indent=2))
print(pd.DataFrame(summary).to_string(index=False))
