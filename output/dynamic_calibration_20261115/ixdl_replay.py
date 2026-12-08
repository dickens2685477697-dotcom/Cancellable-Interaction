"""Causal IxDL formula replay on Study1 positive entry-hold-withdraw trials.

Reconstruct previous accepted speed including the pre-entry observation.
All sources are read-only. Outputs are descriptive, not real trigger accuracy.
"""
from pathlib import Path
import hashlib
import json
import sys
import numpy as np
import pandas as pd

BASE = Path(r'D:/2026.7.18PilotStudy/Collect_kinematic_data/MagicTap_15被试完整分析_20261108')
OUT = Path(__file__).resolve().parent
sys.path.insert(0, r'D:/HLStudy4_22/tools')
from analyze_study1 import same_context

source = BASE / 'run/data.csv'
mapfile = BASE / '试次与原始数据映射.csv'
x = pd.read_csv(source)
m = pd.read_csv(mapfile)
assert len(x) == 76324 and len(m) == 300 and m.Case.is_unique
assert m.participant.nunique() == 15 and m.groupby('participant').size().eq(20).all()

traces = {}
raw_checks = []
cols = ['ReceivedRealtime', 'SourceId', 'TrackingEpoch', 'ReferenceSpaceEpoch',
        'SampleSequence', 'Inside', 'LogicalTrial', 'Velocity', 'VelocityValid',
        'IndexTip_Valid', 'IndexTip_X', 'IndexTip_Y', 'IndexTip_Z']
for session, sm in m.groupby('session', sort=False):
    raw = BASE.parent / session / f'{session}-FastTapIn-continuous.csv'
    d = pd.read_csv(raw, usecols=cols)
    dt = d.ReceivedRealtime.diff()
    valid_dt = dt.gt(0) & dt.le(.05) & same_context(d)
    xyz = d[['IndexTip_X', 'IndexTip_Y', 'IndexTip_Z']]
    pos_ok = d.IndexTip_Valid.eq(1) & xyz.notna().all(axis=1)
    v_ok = pos_ok & pos_ok.shift(fill_value=False) & valid_dt
    vector_v = xyz.diff().div(dt, axis=0).where(v_ok, axis=0)
    v = np.sqrt(vector_v.pow(2).sum(axis=1, min_count=3))
    a_ok = v_ok & v_ok.shift(fill_value=False) & valid_dt
    vector_a = vector_v.diff().div(dt, axis=0).where(a_ok, axis=0)
    a = np.sqrt(vector_a.pow(2).sum(axis=1, min_count=3))
    count = 0
    for row in sm.itertuples(index=False):
        g = x[x.Case == row.Case]
        idx = d.index[(d.LogicalTrial == row.trial) & d.Inside.eq(1)
                      & (d.ReceivedRealtime >= row.entry_s - 1e-7)
                      & (d.ReceivedRealtime < row.exit_s - 1e-7)].to_numpy()
        assert len(idx) == len(g) == row.inside_valid_rows
        assert np.all(np.diff(idx) == 1) and idx[0] > 0
        assert a_ok.loc[idx].all() and v_ok.loc[idx-1].all()
        assert np.allclose(v.loc[idx], g.Velocity, rtol=1e-9, atol=1e-10)
        assert np.allclose(a.loc[idx], g.Acceleration, rtol=1e-9, atol=1e-9)
        assert np.allclose(d.loc[idx, 'Velocity'], g.Velocity, rtol=1e-4, atol=1e-6)
        assert np.allclose(d.loc[idx, 'ReceivedRealtime'] - row.entry_s, g.EnterTime, atol=1e-7, rtol=0)
        pv = v.loc[idx-1].to_numpy()
        assert np.allclose(pv[1:], g.Velocity.to_numpy()[:-1], rtol=1e-9, atol=1e-10)
        assert np.isfinite(pv).all()
        t = g.EnterTime.to_numpy()
        cue = row.hold_complete_s - row.entry_s
        traces[row.Case] = {'participant': row.participant, 'time': t, 'speed': g.Velocity.to_numpy(),
                            'acceleration': g.Acceleration.to_numpy(), 'previous_speed': pv,
                            'hold': (t >= .5) & (t <= cue - .5), 'cue': cue}
        count += len(idx)
    raw_checks.append({'session': session, 'raw_path': str(raw), 'sha256': hashlib.sha256(raw.read_bytes()).hexdigest(),
                       'inside_rows_verified': count, 'preentry_previous_speed_reconstructed': True})
assert len(traces) == 300

configs = [{'name': 'current', 'L': .02, 'H': .03, 'x0': 0., 'x1': .6, 'A': .375}]
for low in [.03, .04, .05]:
    for accel in [1., 1.5, 2.]:
        configs.append({'name': f'L{low:.2f}_H{low+.01:.2f}_A{accel:g}', 'L': low, 'H': round(low+.01, 2), 'x0': 0., 'x1': .6, 'A': accel})
for high in [.05, .08, .10]:
    configs.append({'name': f'L0.05_H{high:.2f}_A2', 'L': .05, 'H': high, 'x0': 0., 'x1': .6, 'A': 2.})

all_detail = []
summary = []
person_detail = []
for cfg in configs:
    detail = []
    hold_by_person = {}
    for case, tr in traces.items():
        t, v, a, pv = (tr[k] for k in ['time', 'speed', 'acceleration', 'previous_speed'])
        threshold = cfg['L'] + (cfg['H']-cfg['L']) * np.clip((pv-cfg['x0'])/(cfg['x1']-cfg['x0']), 0., 1.)
        passes = (v < threshold) & (a < cfg['A'])
        hits = np.flatnonzero(passes)
        # Independent scalar calculation verifies masks, including strict comparisons.
        scalar = np.array([vv < cfg['L']+(cfg['H']-cfg['L'])*min(1.,max(0.,(pp-cfg['x0'])/(cfg['x1']-cfg['x0']))) and aa < cfg['A'] for vv,aa,pp in zip(v,a,pv)])
        assert np.array_equal(passes, scalar)
        hit = int(hits[0]) if len(hits) else None
        no_entry_hits = hits[hits > 0]
        no_entry_hit = int(no_entry_hits[0]) if len(no_entry_hits) else None
        person = tr['participant']
        hold_by_person.setdefault(person, []).extend(passes[tr['hold']].tolist())
        dr = {**cfg, 'Case': int(case), 'participant': person,
              'first_pass_ms': float(t[hit]*1000) if hit is not None else np.nan,
              'first_pass_before_cue': bool(hit is not None and t[hit] < tr['cue']),
              'first_pass_at_entry': hit == 0,
              'first_pass_ms_excluding_entry': float(t[no_entry_hit]*1000) if no_entry_hit is not None else np.nan,
              'trigger_threshold': float(threshold[hit]) if hit is not None else np.nan,
              'trigger_speed': float(v[hit]) if hit is not None else np.nan,
              'trigger_acceleration': float(a[hit]) if hit is not None else np.nan,
              'trigger_previous_speed': float(pv[hit]) if hit is not None else np.nan,
              'entry_previous_speed': float(pv[0]),
              'hold_rows': int(tr['hold'].sum()), 'hold_pass_rows': int(passes[tr['hold']].sum())}
        detail.append(dr)
    q = pd.DataFrame(detail)
    people = []
    for p, h in q.groupby('participant'):
        pr = {**cfg, 'participant': p, 'trials': len(h), 'hold_rows': int(h.hold_rows.sum()),
              'hold_pass_fraction': float(np.mean(hold_by_person[p])),
              'first_pass_ms_p50': float(h.first_pass_ms.median()),
              'first_pass_ms_p95': float(h.first_pass_ms.quantile(.95))}
        for ms in [200, 300, 500]:
            pr[f'first_pass_by_{ms}ms'] = float((h.first_pass_ms <= ms).mean())
        people.append(pr)
    pframe = pd.DataFrame(people)
    sr = {**cfg, 'trials': len(q), 'first_pass_n': int(q.first_pass_ms.notna().sum()),
          'first_pass_before_cue_n': int(q.first_pass_before_cue.sum()),
          'first_pass_at_entry_n': int(q.first_pass_at_entry.sum()),
          'hold_rows': int(q.hold_rows.sum()),
          'hold_pass_fraction_person_equal': float(pframe.hold_pass_fraction.mean()),
          'hold_pass_fraction_worst_person': float(pframe.hold_pass_fraction.min()),
          'hold_pass_fraction_best_person': float(pframe.hold_pass_fraction.max())}
    for pct in [50, 90, 95]:
        sr[f'first_pass_ms_p{pct}'] = float(q.first_pass_ms.quantile(pct/100))
    for ms in [200, 300, 500]:
        sr[f'first_pass_by_{ms}ms'] = float((q.first_pass_ms <= ms).mean())
        sr[f'worst_person_first_pass_by_{ms}ms'] = float(pframe[f'first_pass_by_{ms}ms'].min())
    for field in ['trigger_threshold', 'trigger_previous_speed', 'trigger_speed', 'trigger_acceleration']:
        for pct in [0, 5, 50, 95, 100]:
            sr[f'{field}_p{pct}'] = float(q[field].quantile(pct/100))
    sr['excluding_entry_changed_trials'] = int((~np.isclose(q.first_pass_ms, q.first_pass_ms_excluding_entry, equal_nan=True)).sum())
    summary.append(sr)
    all_detail.extend(detail)
    person_detail.extend(people)

detail_frame = pd.DataFrame(all_detail)
timing_pivot = detail_frame.pivot(index='Case', columns='name', values='first_pass_ms')
fixed_minus_dynamic = timing_pivot['L0.05_H0.05_A2'] - timing_pivot['L0.05_H0.06_A2']
assert (fixed_minus_dynamic >= -1e-6).all()
paired_comparison = {'dynamic': 'L0.05_H0.06_A2', 'fixed': 'L0.05_H0.05_A2',
                     'earlier_trials': int((fixed_minus_dynamic > 1e-6).sum()),
                     'same_trials': int((fixed_minus_dynamic.abs() <= 1e-6).sum()),
                     'later_trials': int((fixed_minus_dynamic < -1e-6).sum()),
                     'paired_time_gain_ms_median': float(fixed_minus_dynamic.median()),
                     'paired_time_gain_ms_mean': float(fixed_minus_dynamic.mean()),
                     'paired_time_gain_ms_max': float(fixed_minus_dynamic.max())}
pd.DataFrame(summary).to_csv(OUT/'ixdl_candidate_summary.csv', index=False, encoding='utf-8-sig', float_format='%.12g')
detail_frame.to_csv(OUT/'ixdl_candidate_trials.csv', index=False, encoding='utf-8-sig', float_format='%.12g')
pd.DataFrame(person_detail).to_csv(OUT/'ixdl_candidate_participants.csv', index=False, encoding='utf-8-sig', float_format='%.12g')
meta = {'formula': 'T=L+(H-L)*clip((previous_speed-x0)/(x1-x0),0,1); speed<T AND vector_acceleration<A',
        'participants': 15, 'trials': 300, 'inside_rows': 76324,
        'entry_previous_speed': 'Reconstructed from immediately preceding native continuous observation, including its prior position/time; all 300 entry previous-speed values valid.',
        'speed_and_acceleration': 'Unfiltered original prepared 3D norms; independently reproduced from raw positions/application timestamps for all 76324 samples.',
        'hold_window': '[entry+0.5 s, withdrawal cue-0.5 s]; 43494 samples; instructed-hold reference, no independent truth labels.',
        'first_pass': 'First in-target sample satisfying formula, no dwell/persistence. Raw positive-trial contact window retained; not a geometry/sampling-complete live-system simulation.',
        'source': str(source), 'source_sha256': hashlib.sha256(source.read_bytes()).hexdigest(),
        'mapping': str(mapfile), 'mapping_sha256': hashlib.sha256(mapfile.read_bytes()).hexdigest(),
        'raw_checks': raw_checks,
        'candidate_selection': 'Current config; 3x3 low-speed/acceleration grid preserving current 0.01 m/s threshold span and 0-0.6 m/s input range; additional span sensitivity at L=0.05,A=2. No optimization.',
        'validation': 'All native sample speed/acceleration and timestamps independently reconstructed; vectorized condition masks checked against scalar formula for all 13 candidates.',
        'limitations': ['Positive instructed-hold trials only: no intent-label accuracy, false-trigger or live success-rate inference.',
                       'Hold reference sample fractions describe samples, not independent trials or subjective stability.',
                       'P10-P15 participant identities require records confirmation.',
                       'Application-receipt timing and AABB Study1 membership retained; deployed geometry/sampling may differ.',
                       'Reported first-pass time is from recorded entry, not measured end-to-end interaction latency.'],
        'paired_dynamic_fixed_comparison': paired_comparison,
        'summary': summary}
(OUT/'ixdl_replay_manifest.json').write_text(json.dumps(meta, ensure_ascii=False, indent=2), encoding='utf-8')
print(pd.DataFrame(summary)[['name', 'first_pass_ms_p50', 'first_pass_ms_p90', 'first_pass_ms_p95', 'first_pass_by_200ms', 'first_pass_by_300ms', 'first_pass_by_500ms', 'hold_pass_fraction_person_equal', 'hold_pass_fraction_worst_person', 'trigger_threshold_p5', 'trigger_threshold_p50', 'trigger_threshold_p95', 'first_pass_at_entry_n']].to_string(index=False))
