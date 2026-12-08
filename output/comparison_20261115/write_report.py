import csv,json,sys,hashlib
from pathlib import Path
sys.stdout.reconfigure(encoding='utf-8')
BASE=Path(__file__).resolve().parents[2];sys.path.insert(0,str(BASE/'tools'))
from study3_trial_reader import strict_rows
ROOT=Path(r'D:\2026.7.18PilotStudy\MagicTap2.0与动态阈值对比分析_20261025\原始数据11.15'); OUT=ROOT.parent/'分析结果_20261115'
R=json.loads((OUT/'analysis.json').read_text(encoding='utf-8'));Q=json.loads((OUT/'replay_diagnostics.json').read_text(encoding='utf-8'))
T=strict_rows(OUT/'trial_metrics.csv'); modes=['ixdlDynamic','magicTap2','magicTap'];names=['动态阈值','Magic Tap 2.0','Magic Tap']
rows=[]
for m,n in zip(modes,names):
    v=R[m]['overall']
    rows.append(f"| {n} | {v['used_time_s']['mean']:.3f} | {v['used_time_s']['median']:.3f} | {1000*v['final_entry_trigger_s']['mean']:.1f} | {1000*v['first_entry_to_trigger_s']['mean']:.1f} | {v['first_entry_successes']}/48（{v['first_entry_successes']/48:.1%}） | {v['failed_entries']} |")
idrows=[]
for i in ['1','2','3']:
    a=[R[m]['by_id'][i] for m in modes]
    idrows.append(f"| ID {i} | {a[0]['diameter_m']*100:.0f} cm / {a[0]['radius_m']*100:.0f} cm | "+' | '.join(f"{v['used_time_s']['mean']:.3f} s；{v['first_entry_successes']}/16" for v in a)+' |')
text='''# 2026年11月15日三种选择技术对比

本组结果：Magic Tap 2.0 的平均任务总耗时最短。动态阈值的最终一次进入后触发比原版 Magic Tap 快，但任务总耗时接近。动态阈值总体首次进入成功率最高，不过优势没有延续到最小目标条件。

## 分析范围与计时定义

- 3个会话，每种技术48个正式试次，共144次。每种技术的ID 1、2、3各16次。ID是难度条件编号，不是被试编号，也不是直接测得的Fitts难度比特数。
- 测试顺序为动态阈值21:06、2.0 21:12、原版21:13。各会话难度顺序均为ID 2→3→1。参与者编号和实验协议字段为空，因此不推断跨被试效应，不将48次试次当48个独立被试。
- 三种技术的48项实际目标布局和目标顺序逐项一致。使用trial-lifecycle中的实际布局，避免被session_start尚未更新的默认球尺寸误导。
- **任务总耗时**：trial-results-v2.usedTime，与trial_start→trial_end相互核对。包含移动、进入后的等待、离开与重新进入。
- **最后一次进入→触发**：trial-results-v2.triggerTime，只测最终成功的那次进入，不包含先前失败尝试。
- **首次进入→最终触发**：以同一试次第一条entry至正式trigger事件的Unity time差计算，包含离开和重新进入。
- **首次进入成功率**：第一段正式接触的结局为trigger的试次数/48。**未触发退出次数**以正式entry-summary计数，既包含cancel，也包含exit_no_trigger，不等同于用户主动取消意图。
- 保留全部正式试次，包括慢试次和日志为0 ms的同帧触发。0 ms表示日志帧时间分辨率下同帧，不表示物理延迟为零。未使用pending state time进行跨技术速度比较。

## 总体结果

| 技术 | 总耗时均值(s) | 总耗时中位数(s) | 最后进入后均值(ms) | 首次进入后均值(ms) | 首次进入成功 | 未触发退出次数 |
|---|---:|---:|---:|---:|---:|---:|
'''+ '\n'.join(rows)+'''

三种技术均完成48/48次，日志errorTimes和errorInTimes均为0。但没有不应选择的负例、矿球或障碍条件，且非目标触发被禁用，不能由此得出误触率为0或抗误触能力更强。

2.0比动态阈值平均每项少约255 ms，总耗时减少20.2%。其中首次进入前的平均时间差约203 ms，首次进入到最终触发的平均时间差约52 ms。因此不能把255 ms全部归因为阈值计算或触发延迟。操作策略、进入时动作和会话顺序都可能影响差异。

动态阈值比原版最后一次进入后的平均触发时间短约88 ms（34.9%），但任务总耗时只少约11 ms（0.9%）。它的首次进入前阶段平均比原版多约138 ms，抵消了进入后阶段约149 ms的优势。总耗时中位数动态为1.157 s、原版为1.144 s，整体没有清晰领先。

## 难度分层

以下每格为“总耗时均值；首次进入成功数”。每个条件16次，目标直径与圆环半径同时变化，不能把条件差异仅归因于目标大小。

| 条件 | 目标直径 / 圆环半径 | 动态阈值 | Magic Tap 2.0 | Magic Tap |
|---|---|---:|---:|---:|
'''+ '\n'.join(idrows)+'''

ID 3中，动态阈值有4项需要重入、累计7次未触发退出；2.0有2项、2次；原版有6项、6次。动态阈值第25项用时3.998 s，其中首次进入前2.409 s，首次进入后1.589 s，累计进入4次。第21项用时2.393 s，累计进入3次。这两项是值得回看动作的具体案例，不能不加说明地剔除。

ID 3动态阈值的“最后一次进入→触发”均值仅94 ms，但“首次进入→最终触发”为282 ms。只报前者会明显低估重入成本。

## 参数与同轨迹离线核验

会话记录的IxDL参数：输入速度范围0–0.6 m/s，输出速度门限0.05–0.06 m/s，加速度门限2 m/s²。公式为：

`T(v_previous) = 0.05 + 0.01 × clamp(v_previous / 0.6, 0, 1)`

触发需同时满足 `v_current < T` 和 `a < 2`。2.0为 `v_current < 0.2 m/s` 且 `a < 11.661 m/s²`。这里的a是速度矢量差除以实际时间差的模；原版Magic Tap的有符号速率变化率不能与它直接混算。

动态阈值实际48次触发时，速度门限平均为0.05064 m/s，范围0.05003–0.05177 m/s。注意这是触发时的分布，不是整个运动过程：进入期间曾达到0.06上限。

用common-motion中已接受的原始运动学样本，在接触内逐样本计算条件，离线复现动态及2.0各自48/48次的实际首次触发样本。每条轨迹只回放到实际选择结束，不补造后续手部轨迹。

- 在动态会话的48条轨迹上，仅将动态速度门限改为固定0.05 m/s并保持a<2，有44/48条（91.7%）仍在完全相同的样本触发。剩余4条在实际轨迹结束前尚未满足固定门限，无法估计它们之后要多等多久。
- 同样的动态轨迹改按2.0条件，45/48条可以更早满足触发条件，3条同样本满足。可提前量中位数110.5 ms、均值172.9 ms，包含部分能在更早接触段就满足条件的情形。
- 在2.0的48条轨迹上，只有2条在实际触发结束前已满足动态条件，46条仍未满足。它们的后续动态触发时间被实际结束截断，不能写成动态失败率95.8%。

这些是固定已观测轨迹的条件核验，不是用户真实换用技术后的任务耗时预测。结论是：本组数据中动态映射相对固定低门限的增益有限，当前实现大部分时间表现接近严格的低速确认。该组正例不足以唯一确定输入速度上限0.6应改为多少，也不能仅为追求更快而把2.0阈值直接移植为最优值。

## 接触点与环境的影响

按当前代码，原版Magic Tap采用指尖或食指远端关节进入球的轴对齐包围盒判定；动态阈值与2.0使用指尖进入真实球体。原版还存在准备与HesTime=0.06 s等待机制。此次未改接触点，因此原版比较包含接触区域差异。

原版正式触发的缓存快照中，有3/48次显示指尖在包围盒外、远端关节在包围盒内，分别为第18、20、23项，均在ID 3。另有6/48次快照的指尖位于真实球体外，包含上述情形。这说明这一区别在本组记录中实际出现过，但缓存快照与改算法后的结果不能直接等同，不把这3次或6次定义为误触或删除。

动态与2.0具有相同的shared-provider-v3运动学规则、时间戳来源及接触定义，接触点差异主要影响与原版的比较。记录showModeReadyRing=true，当前代码只在动态模式入球时调用准备环，因此动态和2.0的视觉反馈仍有差别。

两种共享运动学模式的有效样本时间间隔中位数分别约13.972 ms和13.951 ms，不能把设置里的50 Hz当实际运动学更新率。动态样本间隔P95约27.64 ms、2.0约16.48 ms，存在调度间隔差异。两组均按实际时间差计算。原版元数据正确记录为magictap-provider-v1及同一来源时间戳；没有共同运动学逐样本文件，不宣称三者的全部逐样本数值完全一致。

## 数据质量与日志解释

- 144次正式试次全部有起止、结果和对应触发；正式进入事件无未闭合、重复、推断起点、接触中改参数或跟踪丢失标记。总耗时与生命周期时间差的最大偏差小于0.007 ms。
- 2.0 manifest仍为open，hand-updates最后一行截断（15列，正常16列）。该行Unity time约77.254 s，最后正式试次结束于59.012 s，相差18.242 s，属于试次结束后的记录。核心trial、entry、common-motion文件完整，本次这些指标可用，但不应称完整会话已正常关闭。
- 原版triggerCondition此次正确记为B 38次、A 10次。triggerSpeed/previousSpeed/speedThreshold/triggerAcceleration仍为NA，所以不能把这四列的NA替换成0；原版只能另查有符号速率变化的快照。
- 原版cancelTimes全为0，但有10次exit_no_trigger。它不是统一的未成功尝试计数。动态第33项cancelTimes=1，却只有一次正式进入并成功；边界日志可见该项之前、正式任务尚未开始时有一次cancel，故不能将该1次算为正式失败。统一分析使用正式进入日志。
- 所有会话为WindowsEditor记录，构建GUID为空、构建戳不可用。当前代码可解释记录，但没有不可变构建标识可证明采集时所有源码版本；后续正式实验应留存构建版本。

## 对下一轮的含义

这组数据可作为预实验和当前整套技术的描述比较。现有证据不支持“动态阈值已经比2.0快”或“动态阈值已经整体优于原版”。

下一轮若要单独检验动态映射，需将“固定0.05、加速度2”作为消融对照，并保持同样的接触判定和视觉反馈；它能区分低门限本身与动态映射的贡献。优先检查ID 3的进入速度、短暂穿越与重入过程。参数搜索需同时覆盖正确选择与不应触发的动作，另留验证数据，并平衡技术顺序。当前这48次正向选择不能给出可信的最优上限或误触权衡。

## 图与可追溯文件

![对比图](comparison_overview.png)

- trial_metrics.csv：144项正式试次，含原字段与事件推导指标。
- paired_descriptive.csv：相同目标顺序的描述差值，不作独立被试推断。
- same_trajectory_replay.csv：有限轨迹的阈值回放，空时间表示实际结束前未观察到，不代表永不触发。
- analysis.json、replay_diagnostics.json：汇总、分层、审计及核验结果。
- source_manifest.json：全部原始文件路径、大小与SHA-256，原始数据保持不变。

分析脚本位于 D:/HLStudy4_22/output/comparison_20261115/，依次运行analyze.py、replay_and_plot.py、write_report.py。统计只依赖numpy和标准库，绘图使用matplotlib。两份回放计算均通过实际触发样本匹配断言。
'''
(OUT/'分析说明.md').write_text(text,encoding='utf-8')
# Final checks tie headline results to independent trial counts and original hashes.
for m in modes:
    ts=[x for x in T if x['mode']==m];v=R[m]['overall']
    assert len(ts)==48 and len({x['trial'] for x in ts})==48
    assert sum(int(x['legacy_inTargetTimes'])-1 for x in ts)==v['failed_entries']
    assert sum(int(x['legacy_inTargetTimes'])==1 for x in ts)==v['first_entry_successes']
    assert max(abs(float(x['used_time_s'])-float(x['before_first_entry_s'])-float(x['first_entry_to_trigger_s'])) for x in ts)<1e-5
for s in json.loads((OUT/'source_manifest.json').read_text(encoding='utf-8')):
    assert hashlib.sha256(Path(s['path']).read_bytes()).hexdigest()==s['sha256'],s['path']
print('Verified: 144 unique trials, entry counts, time decomposition, replay agreement, original file hashes unchanged.')
print('Report:',OUT/'分析说明.md')
