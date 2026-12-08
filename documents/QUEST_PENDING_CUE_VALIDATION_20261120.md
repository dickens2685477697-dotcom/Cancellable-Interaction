# Quest 实机 Pending 提示与取消时长验证清单

适用代码基线：`master 0848fce`。覆盖 Inspector 中编号 1 至 15 的技术，验证正式 Study3 取消实验中的黄绿球提示及 `cancelCueToSuccessSeconds`。以下方框均为待执行项，实际结果由验证人员填写。

黄球表示本试次需要取消，绿球表示需要正常确认。提示应从该技术进入 Pending 后出现；开启显示延迟时，从 Pending 开始等待配置的延迟。这里的 Pending 是程序进入可等待确认或取消的准备状态，各技术的进入条件见第三节。

## 一 验证前准备

- [ ] 使用包含 `0848fce` 的重新构建 APK，记录构建对应提交及 APK 文件名，确认 Quest 当前启动的是这份构建。
- [ ] 使用 Study3 实验场景，`executionMode = Study3Experiment`、`enableMineBall = true`；正式试次已启动。单独预览不计入本次验收。
- [ ] 记录设备型号、系统版本、左右手、测试人员、日期、显示刷新率与录屏帧率。判断画面以头显内实际观感为准，同时保留录像。
- [ ] 填写验证专用 participant、block、protocol 等标记，避免与正式受试者数据混用。
- [ ] 记录实际生效的共享参数和 `settingsRevision`，尤其是显示延迟、Dwell 确认时限、取消时限、Speed 最低及最高速度、Direction 方向与最低速度、Release 距离增量。
- [ ] 核对 `SelectionSettings` 应用后的生效值。Inspector 编号不是枚举值，切换技术后按第三节的名称与枚举值双重确认。
- [ ] 主要计时验证保持 `Time.timeScale = 1`，在目标始终可见、手部稳定追踪的条件下进行。
- [ ] 先录一小段并导出日志，确认有本会话的 `*-trial-results-v2.csv`，其中 `schemaVersion = 4`，有 `cancelCueToSuccessSeconds` 列。

| 本次配置 | 填写 |
| --- | --- |
| 设备及系统版本 | |
| APK 文件及代码提交 | |
| 测试人员及日期 | |
| 会话 sessionId 及 blockLabel | |
| 刷新率及录屏帧率 | |
| 无延迟配置 A | `enableMineBallRevealDelay = false` |
| 延迟配置 B | 开启延迟；实际 `mineBallRevealDelayTime = ____ s` |
| 时限及方向参数的记录位置 | |

延迟配置可先用 `D = 0.2 s`，但必须小于该技术的自动取消或确认窗口，并留出观察和操作时间。若实际窗口短于延迟，应按第五节的“提示前结束”用例记录，不能要求本来已结束的试次继续显示提示。需要拉长窗口时，使用单独标记的验证配置并记录改动。

## 二 每种技术都执行的步骤

每次试次保持目标在视野内，按以下顺序检查。建议配置 A 每种技术完成绿球正常确认 3 次、黄球正确取消 3 次；配置 B 各 1 次，共 120 个完成试次。开始时可先各做 1 次确认流程，再补足重复次数。

- [ ] 只接触或接近目标而尚未满足该技术 Pending 条件时，没有提前泄露黄绿提示。Dwell、010-Direction、010-Contact 的接触本身就是 Pending，按第三节判断。
- [ ] 执行 Pending 动作；配置 A 在随后正常渲染时显示正确颜色，配置 B 从这一步开始等待 D，再显示正确颜色。
- [ ] 同一次 Pending 持续期间颜色保持正确，没有每帧闪回、反复重启延迟或重复改变计时起点。
- [ ] 绿球按正常确认动作完成；黄球按取消动作完成，核对画面、声音、目标推进和日志结果是否一致。
- [ ] 结束或完全退出后，旧提示及旧延迟任务不再影响下一次尝试。
- [ ] 记录 `sessionId / trialSequence / Case / ID / modeSelected / ballIndex` 和录像位置，按第四节核对结果。

## 三 15 种技术逐项检查

表中的“松开”指结束 Pinch；“Release 取消手势”指折叠手指相对 Pending 内最小距离的张开增量达到门槛，两者分别操作。Pinch 类在要求接触时，至少一个相关指尖仍需接触目标。

| 编号及技术 | 枚举值 | 进入 Pending 的动作 | 绿球正常确认 | 黄球正确取消 | 记录 |
| --- | --- | --- | --- | --- | --- |
| 1 Pinch-Release-Trigger | 13 | 食指或拇指接触目标后，产生有效 PinchStart，进入 armed | 保持目标接触并松开 Pinch | 保持 Pinch，将食指和拇指均移出目标 | □提示 □确认 □取消 □日志 |
| 2 Pinch-Dwell | 9 | 目标接触期间开始有效 Pinch，启动捏合等待计时 | 取消时限到达前，在目标接触期间松开 | 持续捏合并保持接触，等待 `pinchDwellCancelTime` 到达 | □提示 □确认 □取消 □日志 |
| 3 Pinch-Direction | 27 | 接触目标后有效 PinchStart，进入 armed | 未满足方向取消时，在接触期间松开 | 保持捏合，沿配置的取消方向移动捏合中心，满足连续判定 | □提示 □确认 □取消 □日志 |
| 4 Pinch-Thumb-Swipe | 16 | 目标接触期间产生新的有效 PinchStart，姿态数据有效并开始 tracking | PinchEnd 时拇指已离开食指贴合范围 | 沿食指滑动并结束 Pinch，PinchEnd 时拇指仍处于食指贴合范围 | □提示 □确认 □取消 □日志 |
| 5 Dwell | 1 | 食指有效进入目标，启动等待 | 在目标内等待确认时限 | 确认时限到达前离开目标 | □提示 □确认 □取消 □日志 |
| 6 Dwell-Release | 11 | 食指有效进入目标，开始等待并建立 Release 跟踪 | 未取消，保持接触到 Dwell 确认 | 确认前做 Release 取消手势 | □提示 □确认 □取消 □日志 |
| 7 Dwell-Direction | 28 | 食指有效进入目标，开始等待 | 未满足方向取消，保持接触到 Dwell 确认 | 确认前沿配置方向移动食指，满足连续判定 | □提示 □确认 □取消 □日志 |
| 8 Speed | 21 | 食指在目标内，首次满足有效速度 ≤ `speedMinThreshold` | Pending 后速度达到 `speedMaxThreshold` | Pending 后、高速确认前离开目标 | □提示 □确认 □取消 □日志 |
| 9 Speed-Dwell | 22 | 同 Speed，达到低速准备条件 | 超时前达到高速确认条件 | 保持目标接触且不触发高速确认，等待 `pinchDwellCancelTime` | □提示 □确认 □取消 □日志 |
| 10 Speed-Release | 15 | 达到低速准备条件，同时建立 Release 跟踪 | 未取消，随后达到高速确认条件 | 高速确认前做 Release 取消手势 | □提示 □确认 □取消 □日志 |
| 11 Speed-Direction | 26 | 达到低速准备条件 | 沿不会满足方向取消的方向达到高速；方向分类也须允许确认 | Pending 后沿配置方向移动食指，满足连续判定 | □提示 □确认 □取消 □日志 |
| 12 010-Release | 7 | 进入目标后满足 React 准备条件，`isReact` 置为 true | React 后未取消，离开目标确认 | React 后做 Release 取消手势 | □提示 □确认 □取消 □日志 |
| 13 010-Time | 5 | 进入目标后满足 React 准备条件，`isReact` 置为 true | React 后，在取消时限前离开目标 | React 后保持待确认，超过 `fastTapCancelTime` | □提示 □确认 □取消 □日志 |
| 14 010-Direction | 24 | 食指有效进入目标 | 未满足方向取消便离开目标 | 沿配置方向移动食指，满足连续判定 | □提示 □确认 □取消 □日志 |
| 15 010-Contact | 23 | 食指有效进入目标，建立退出区域判定 | 从配置的触发区域退出 | 从触发区域以外的位置退出 | □提示 □确认 □取消 □日志 |

逐项操作时额外注意：

- [ ] Pinch-Dwell 的等待是取消条件；绿球应在取消时限前松开，不能把它当成 Dwell 的到时确认。
- [ ] Pinch-Thumb-Swipe 在 PinchEnd 时按贴合距离决定结果。球外已经捏合再移入，不应直接进入这项技术的 tracking；重新产生球内 PinchStart 后再检查提示。
- [ ] 四项 Speed 技术仅进入目标但尚未低速准备时不显示提示。Speed 提前离开、Speed-Direction 提前满足方向，也不能计为本轮 Pending 后的成功取消。
- [ ] Speed-Dwell 的取消窗口从低速准备开始，不能把进球至低速准备的时间算进取消等待。
- [ ] 010-Release 与 010-Time 要等 React 准备，不能只进入目标就显示提示。准备动作按当前 React 的速度、加速度等有效条件执行。
- [ ] 010-Direction 与 010-Contact 在接触时进入 Pending，不等待 React；不要误选 `direction010Test = 25`。
- [ ] Direction 按当前方向轴配置验证。连续四次满足速度和角度条件的新手部更新才取消；静止或低于最低速度时不应取消。Pinch-Direction 跟踪捏合中心，其余跟踪食指。
- [ ] 010-Contact 可在验证配置中打开 `showContact010TriggerRegion`，分别从区域内外退出，不用“离球都是取消”的规则代替区域判定。

## 四 日志字段与通过标准

读取本会话 `Application.persistentDataPath/Logs/<会话>/` 中的 `<会话>-trial-results-v2.csv`。文件名保留 v2，当前字段版本是 schema 4；本版本应为 48 列，列名唯一，每行列数与表头一致。

- [ ] `modeSelected` 与第三节枚举值一致，`sessionId / trialSequence / settingsRevision` 能对应操作记录和生效参数。
- [ ] 新列顺序为 `pending state time, triggerTime, cancelTime, cancelCueToSuccessSeconds`，按列名读取。
- [ ] 黄球成功取消的结果中，`expectedAction = cancel`、`actualAction = cancel`、`taskResult = success`，并核对 `isMineBall(need cancel)` 和 `successfully_Canceled`。
- [ ] 绿球正常确认在默认选择意图下对应 `actualAction = trigger`、`taskResult = success`。若手工配置了其他 declaredIntent，另行记录其结果语义。
- [ ] `cancelReason` 与该技术和实际动作相符，不能只凭声音认定取消成功。

| 试次情形 | `cancelCueToSuccessSeconds` 预期 |
| --- | --- |
| 黄球已被记录到可见渲染帧，随后成功取消 | 有限、非负的秒数；正常可观察的反应应大于零 |
| 绿球正常确认 | `NA` |
| 黄球误提交，没有成功取消 | `NA` |
| 延迟结束前已经成功取消，黄球没有形成可记录的可见帧 | `NA`，不能以 0 替代 |
| 黄球尚无有效可见帧时间戳，或该时间戳已因失追清理 | `NA` |
| 尝试退出、被中止或绿球误取消，尚未完成试次 | 不保证有完成结果行；转查事件、进入汇总和 lifecycle，不要求伪造结果行 |

`pending state time` 是本次连续接触开始至首次 Pending 的游戏时间差；Dwell 等在有效接触时立即 Pending 的情形通常为 0。`cancelCueToSuccessSeconds` 使用单调实时时钟，起点是代码记录的黄球可见帧帧末，终点是成功取消分支调用 `CompleteSelection()` 时。它包含显示后的等待、人的动作和系统判定开销，也包含判定至完成回调的少量代码执行时间。

原有 `cancelTime` 的口径随旧技术流程而异，可能为 0。它与新字段不要求相等；也不能把 `pending state time`、`triggerTime` 与新字段直接相减来复算。

## 五 延迟与状态切换检查

| 用例 | 操作 | 通过标准 | 结果 |
| --- | --- | --- | --- |
| 显示延迟从 Pending 开始 | Pinch 先接触再等待后捏合；Speed 先接触再低速准备；010 先接触再进入 React | 准备之前无黄绿提示；提示在 Pending 后等待 D 出现，提前接触的等待不抵扣 D | □ |
| 取消早于提示 | 开启延迟，在提示前按有效取消动作结束黄球试次 | 不迟到闪黄；若无黄球可见帧则新时长为 NA；下一试次不受影响 | □ |
| 延迟期间退出再进入 | Pending 后在 D 到达前退出，再完整执行一次准备 | 旧延迟任务失效；新提示按新一次 Pending 重新等待 D | □ |
| 连续准备更新 | 保持同一次接触及 Pending，让准备条件多次满足 | 延迟不被反复重启；已出现的黄球时间起点不逐帧刷新 | □ |
| 两指接触切换 | Pinch 中一指退出而另一指仍接触，再完全退出并重入 | 未完全退出时不误判全接触结束；完全退出后新一次准备使用新起点 | □ |
| 关闭准备圆环 | 关闭 `showModeReadyRing` 后重复绿球确认和黄球取消 | 圆环隐藏，但 Pending 仍建立，提示和时长仍正常 | □ |
| Pending 前取消动作 | Speed 未低速准备时退出或做方向动作；010-Release 未 React 时张手 | 不提前显示提示，不产出冒充 Pending 后取消的有效时长 | □ |
| 手部失追 | 黄球显示后让手部失追，再恢复并重新准备 | 旧提示和计时起点清理；恢复后的有效记录不沿用失追前的起点 | □ |
| 连续不同结果 | 黄球取消→绿球确认→黄球误提交→黄球取消 | 中间两项时长为 NA，末项使用自己的黄球起点，不复制前项数值 | □ |
| 切换技术和新会话 | 完整结束当前尝试后切换技术，再重新开始会话 | 新技术按自己的 Pending 条件提示，结果标识与参数正确，无旧黄球计时残留 | □ |
| 目标先在视野外 | 在视野外进入 Pending，再看回目标，保留头显录像 | 检查黄球时间起点是否早于参与者可见画面；若其他相机提前使 renderer 可见，作为计时问题记录 | □ |
| 暂停或摘戴恢复 | 黄球后暂停再恢复，单独标记这组试次 | 核对 pause/resume 标记及是否发生失追。跨暂停的值单列，不能当成连续有效反应；不预设暂停一定重置计时 | □ |

## 六 取消时长专项复核

### 手动取消的长短对照

- [ ] 在可自主决定取消时机的技术中，例如 Pinch-Release-Trigger、Speed、010-Direction，分别做看到黄球后较快取消和刻意多等待一段时间再取消。
- [ ] 两种操作各重复 3 次，确保都没有先触发正常确认。长等待组的新时长应相应变长，不能始终为同一常数或接近零。
- [ ] 对照录像中黄球首次出现及取消反馈位置做数量级检查；实际反应快慢不作为识别是否通过的固定阈值。

### 自动取消的延迟对照

- [ ] 对 Pinch-Dwell、Speed-Dwell 和 010-Time，分别固定各自取消窗口 T，比较无延迟与延迟 D 两种配置；两组都保持正确 Pending，避免其他取消或确认分支。
- [ ] 在 `timeScale = 1`、目标持续可见且 T > D 时，无延迟的新时长应接近 T；延迟后的新时长应接近 T − D。渲染帧末、协程恢复和回调调度会产生偏差，不要求浮点值精确相等。
- [ ] 示例仅用于验证：T = 0.5 s、D = 0.2 s，对应约 0.5 s 和约 0.3 s。分别记录实测刷新率、录像分辨率及误差范围，不把示例数值替代实际参数。
- [ ] 若 D 已覆盖取消窗口，可能在黄球首帧前自动取消，此时应为 NA；不能强行要求出现约 0 秒的有效反应时间。

### 精确时间复算的条件

当前结果 CSV 只保存相减后的时长，未独立保存 `YellowCueFrameRealtime` 和 `CompleteSelection()` 的结束实时时间戳，因此现有 CSV 可做字段、缺失值、长短对照及数量级验证，不能独立精确复算这两个端点。

- [ ] 若需毫秒级验收，另用验证构建在同一实时时钟下记录这两个端点，核对两者之差与 CSV 中的秒数；保留可关联的 session、trial 和目标标识。
- [ ] 头显录像用于核对实际提示和反馈顺序；录屏或投屏的采样与延迟需要计入误差，声音或下一目标出现也不是 `CompleteSelection()` 的精确时间标记。
- [ ] 区分“字段按应用时间正确记录”与“提示真正到达眼睛的时间”。当前起点来自 `WaitForEndOfFrame` 与 `renderer.isVisible`，不是显示扫描或光子到达测量，且要排查其他相机参与可见性判断的影响。

## 七 数据导出与记录

- [ ] 正常结束短会话后导出整个会话目录，保留原始 CSV、事件、进入汇总、完整设置、lifecycle 和 manifest，另存录像。
- [ ] 有正常关闭路径的会话检查 manifest 的 `loggingStatus = closed`；崩溃、强退、写入失败和未正常关闭的会话另列。
- [ ] 在项目根目录运行已有读取器做结构检查，将占位路径换成本次导出的文件路径；它不自动判定全部实机行为是否正确。

```powershell
python tools/study3_trial_reader.py "D:\QuestValidation\<会话>\<会话>-trial-results-v2.csv"
```

每个失败项至少保留一条可复现记录；重复试次可复制下表。

| 技术及配置 | sessionId 与 trialSequence | Case 与 ID 及 ballIndex | 颜色及实际动作 | 提示是否正确 | 新时长或 NA | 录像位置及问题 |
| --- | --- | --- | --- | --- | --- | --- |
| | | | | | | |
| | | | | | | |
| | | | | | | |

## 八 验收结果

- [ ] 15 项技术均完成黄球取消与绿球确认，Pending 时机、颜色和结果一致。
- [ ] 开启及关闭延迟均已覆盖，延迟从 Pending 开始，旧协程不影响重入和下一试次。
- [ ] 所有可记录黄球首帧后的成功取消都有有效时长；不适用情形按第四节为 NA 或无完成结果行，无串值、负数或非有限数。
- [ ] 手动长短对照和三项自动取消对照通过；失追、视野、暂停等异常样本已单列。
- [ ] 已明确时间验收达到“字段与数量级检查”还是“含独立端点的精确复算”，未完成的项目保留待验标记。

执行人员：________　日期：________　结论：□通过　□有条件通过　□未通过

未解决问题及关联试次：________________________________________________

代码核对入口：`S2AccMode.cs` 的 `UsesPendingMineBallCue`、各 `Set…Mode`、`RecordPendingStateEntry`、`CompleteSelection`；`S2Player.cs` 的 `RevealPendingMineBallCue`、`DelayMineBallReveal`、`RecordYellowCueFrame`；`Study3LegacyTrialCsv.cs` 的 schema 4 表头与 `NormalizeWithTiming`；`Study3AttributionRecorder.cs` 的 `WriteNormalized`。
