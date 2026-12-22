# Spec: atomic-save-persistence

## ADDED Requirements

### Requirement: 存档写入必须原子化并在主档损坏时自动回退 .bak 备份

`AtomicJsonStorage` SHALL persist JSON payloads via `.tmp` write, `.bak` backup of any existing primary file, and atomic move-replace to target; on load, if the primary file is missing or corrupted, it SHALL fall back to `.bak` and report recovery.

#### Scenario: 主档截断损坏后自动从 .bak 恢复
- **WHEN** 成功保存 `meta_save.json` 后再次保存生成 `.bak`，随后将主档内容截断破坏并重新加载
- **THEN** 加载器 SHALL 自动从 `.bak` 恢复有效数据且不抛出未处理异常

### Requirement: 存档加载必须校验 saveVersion 并拒绝高于当前版本的存档

`MetaSaveSerializer` and `RunStateSerializer` SHALL stamp `"saveVersion": 1` on every saved file and SHALL throw `SaveVersionTooNewException` if `saveVersion > 1`, refusing to silently downgrade or overwrite newer save data.

#### Scenario: 读取高版本存档被拒绝
- **WHEN** 读取 `saveVersion: 99` 的 `meta_save.json` 或 `run_state.json`
- **THEN** 加载器 SHALL 抛出 `SaveVersionTooNewException`

### Requirement: run_state.json 节点快照恢复必须保持 100% 确定性状态与后续哈希一致

`RunStateSerializer` SHALL serialize all `ulong` seeds and `DeterministicRng` 4-word states as decimal strings, persist only node-boundary `RunState` snapshots (never mid-turn combat action queues), and restoring via `RunController.RestoreFromSnapshot` SHALL yield the exact same `ComputeRunHash()` before and after continuing the run deterministically.

#### Scenario: 局中节点快照保存、恢复并继续推进哈希完全一致
- **WHEN** 在第一幕运行中于节点边界保存 `run_state.json`，从磁盘加载到全新 `RunController` 后继续推进若干节点
- **THEN** 恢复后继续推进的 `ComputeRunHash()` SHALL 与不中断直接推进的结果逐字符一致
