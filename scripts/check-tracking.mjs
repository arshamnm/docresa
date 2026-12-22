import { readdirSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import assert from 'node:assert/strict';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const ids = Array.from('ABCDEFGH', letter => `1${letter}`);
const planPath = 'docs/plans/Docresa_Phase_1_Implementation_Plan.md';
const milestonePath = id => `docs/tracking/milestones/${id}.md`;
const escape = value => value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
const clean = text => text.replace(/^```[^\n]*\n[\s\S]*?^```[^\n]*$/gm, '');
const field = (text, key) => text.match(new RegExp(`^- ${escape(key)}: (.*)$`, 'm'))?.[1]?.trim() ?? '';
const header = text => text.split(/^## /m)[0];
const sections = text => [...text.matchAll(/^### (.+)$/gm)].map((match, index, all) => ({
  id: match[1], body: text.slice(match.index, all[index + 1]?.index ?? text.length).split(/^## /m)[0],
}));

function resolveLink(from, value) {
  const match = value.match(/^\[[^\]]+\]\(([^)]+)\)$/);
  if (!match) return null;
  const [target, anchor] = match[1].split('#');
  if (/^[a-z]+:/i.test(target) || target.startsWith('/')) return null;
  const file = path.posix.normalize(path.posix.join(path.posix.dirname(from), target));
  if (file.startsWith('../')) return null;
  return { file, anchor };
}

export function checkTracking(files) {
  const errors = [];
  const expect = (condition, message) => { if (!condition) errors.push(message); };
  const read = file => {
    expect(files.has(file), `Missing file: ${file}`);
    return files.get(file) ?? '';
  };
  const reference = (from, value, label, passing = false) => {
    const link = resolveLink(from, value);
    expect(Boolean(link), `${label}: expected a repository Markdown link`);
    if (!link) return;
    const target = read(link.file);
    if (link.anchor) {
      const headings = [...target.matchAll(/^#{1,6} (.+)$/gm)];
      const slug = text => text.toLowerCase().replace(/[^\p{L}\p{N}_ -]/gu, '').replace(/ /g, '-');
      expect(headings.some(h => slug(h[1]) === link.anchor), `${label}: missing anchor ${link.anchor}`);
    }
    if (passing) {
      expect(/^docs\/tracking\/sessions\/S\d{4,}\.md$/.test(link.file), `${label}: evidence must be a session check`);
      const block = sections(target).find(s => s.id.toLowerCase() === link.anchor);
      expect(Boolean(block) && field(block.body, 'Result') === 'passed', `${label}: referenced check has not passed`);
    }
    return link;
  };

  const plan = read(planPath);
  const start = plan.indexOf('## 16. Milestone work breakdown for Luna');
  const end = plan.indexOf('## 17. Traceability and final acceptance');
  expect(start >= 0 && end > start, 'Plan section 16 boundaries missing');
  const scope = plan.slice(Math.max(0, start), end > start ? end : undefined);
  const heads = [...scope.matchAll(/^### (1[A-H]) — (.+)$/gm)];
  expect(heads.map(h => h[1]).join(',') === ids.join(','), 'Plan must contain milestones 1A through 1H in order');
  const expectedTasks = new Set();
  const records = [];
  let taskCount = 0;
  let verifiedCount = 0;
  for (const [index, id] of ids.entries()) {
    const from = milestonePath(id);
    const text = read(from);
    const meta = header(text);
    const source = heads[index] ? scope.slice(heads[index].index, heads[index + 1]?.index ?? scope.length) : '';
    const tasks = [...source.matchAll(/^\d+\. \*\*([A-H]\d{2}):\*\* (.+)$/gm)];
    const blocks = sections(text);
    expect(field(meta, 'Milestone') === id, `${id}: incorrect Milestone field`);
    const state = field(meta, 'State');
    expect(['pending', 'in_progress', 'blocked', 'review_deferred', 'awaiting_review', 'accepted'].includes(state), `${id}: invalid milestone state`);
    const authorized = field(meta, 'Authorization');
    expect(['granted', 'not_granted'].includes(authorized), `${id}: invalid Authorization`);
    if (state === 'pending') {
      expect(authorized === 'not_granted', `${id}: pending milestone cannot already be authorized`);
      expect(field(meta, 'Authorization evidence') === 'none', `${id}: pending authorization evidence must be none`);
    } else {
      expect(authorized === 'granted', `${id}: started milestone lacks authorization`);
      reference(from, field(meta, 'Authorization evidence'), `${id} authorization`);
      expect(records.every(r => ['accepted', 'review_deferred'].includes(r.state)), `${id}: predecessor not accepted or explicitly review-deferred`);
    }
    const unique = new Set(blocks.map(b => b.id));
    expect(unique.size === blocks.length, `${id}: duplicate task/gate heading`);
    const taskBlocks = blocks.filter(b => /^[A-H]\d{2}$/.test(b.id));
    expect(taskBlocks.map(b => b.id).join(',') === tasks.map(t => t[1]).join(','), `${id}: task inventory/order differs from plan`);
    for (const task of tasks) {
      expect(!expectedTasks.has(task[1]), `Duplicate plan task ${task[1]}`);
      expectedTasks.add(task[1]);
      taskCount++;
      const block = taskBlocks.find(b => b.id === task[1]);
      if (!block) continue;
      expect(field(block.body, 'Requirement') === task[2], `${task[1]}: requirement differs from plan`);
      const taskState = field(block.body, 'State');
      expect(['pending', 'in_progress', 'blocked', 'verified'].includes(taskState), `${task[1]}: invalid task state`);
      expect(Boolean(field(block.body, 'Evidence')), `${task[1]}: missing Evidence field`);
      if (state === 'pending') expect(taskState === 'pending', `${task[1]}: work claimed before milestone authorization`);
      if (taskState === 'verified') {
        verifiedCount++;
        reference(from, field(block.body, 'Evidence'), task[1], true);
      }
    }
    const gates = blocks.filter(b => /^1[A-H]-G\d{2}$/.test(b.id));
    expect(gates.length > 0, `${id}: no gate checks`);
    expect(blocks.length === taskBlocks.length + gates.length, `${id}: unrecognized task/gate heading`);
    const gateStates = gates.map((gate, gateIndex) => {
      expect(gate.id === `${id}-G${String(gateIndex + 1).padStart(2, '0')}`, `${id}: gate IDs are not sequential`);
      const gateState = field(gate.body, 'State');
      expect(['not_run', 'passed', 'failed', 'blocked'].includes(gateState), `${gate.id}: invalid check state`);
      expect(Boolean(field(gate.body, 'Requirement')), `${gate.id}: missing requirement`);
      expect(Boolean(field(gate.body, 'Evidence')), `${gate.id}: missing Evidence field`);
      if (state === 'pending') expect(gateState === 'not_run', `${gate.id}: gate claimed before authorization`);
      if (gateState === 'passed') reference(from, field(gate.body, 'Evidence'), gate.id, true);
      return gateState;
    });
    const aggregate = gateStates.every(s => s === 'not_run') ? 'not_run'
      : gateStates.every(s => s === 'passed') ? 'passing'
        : gateStates.some(s => ['failed', 'blocked'].includes(s)) ? 'failing' : 'incomplete';
    expect(field(meta, 'Gate checks') === aggregate, `${id}: Gate checks aggregate should be ${aggregate}`);
    const sourceGate = source.match(/^\*\*Gate:\*\* (.+)$/m)?.[1];
    const copiedGate = text.match(/## Gate source\n\n([\s\S]*?)\n\n## Gate checks/)?.[1];
    expect(Boolean(sourceGate) && sourceGate === copiedGate, `${id}: gate source differs from plan`);
    if (['awaiting_review', 'accepted'].includes(state)) {
      expect(taskBlocks.every(t => field(t.body, 'State') === 'verified'), `${id}: review/acceptance has unfinished tasks`);
      expect(aggregate === 'passing', `${id}: review/acceptance has unpassed gate checks`);
      const report = reference(from, field(meta, 'Gate report'), `${id} gate report`);
      if (report) expect(field(read(report.file), 'Milestone') === id, `${id}: wrong gate report milestone`);
    }
    if (state === 'review_deferred') {
      expect(taskBlocks.every(t => field(t.body, 'State') === 'verified'), `${id}: review deferral requires all tasks verified`);
      reference(from, field(meta, 'Review deferral evidence'), `${id} review deferral`);
      expect(field(meta, 'Gate report') === 'none', `${id}: defer review before a gate report is ready`);
      expect(field(meta, 'Gate acceptance evidence') === 'none', `${id}: review-deferred milestone cannot be accepted`);
    }
    if (state === 'accepted') reference(from, field(meta, 'Gate acceptance evidence'), `${id} acceptance`);
    else expect(field(meta, 'Gate acceptance evidence') === 'none', `${id}: acceptance evidence before acceptance`);
    records.push({ id, state });
  }

  const sessions = [...files.keys()].filter(f => /^docs\/tracking\/sessions\/S\d{4,}\.md$/.test(f))
    .sort((a, b) => Number(a.match(/S(\d+)\.md$/)[1]) - Number(b.match(/S(\d+)\.md$/)[1]));
  expect(sessions.length > 0, 'No session record');
  for (const file of sessions) {
    const text = read(file);
    const sessionId = path.posix.basename(file, '.md');
    expect(field(header(text), 'Session') === sessionId, `${file}: incorrect Session field`);
    expect(['in_progress', 'completed', 'interrupted'].includes(field(header(text), 'Status')), `${file}: invalid session status`);
    const checks = sections(clean(text)).filter(s => /^S\d+-C\d+$/.test(s.id));
    expect(new Set(checks.map(c => c.id)).size === checks.length, `${file}: duplicate check ID`);
    for (const check of checks) {
      expect(check.id.startsWith(`${sessionId}-C`), `${file}: check belongs to another session`);
      const result = field(check.body, 'Result');
      expect(['not_run', 'passed', 'failed', 'blocked'].includes(result), `${check.id}: invalid Result`);
      const kind = field(check.body, 'Kind');
      expect(['automated', 'manual'].includes(kind), `${check.id}: invalid Kind`);
      expect(Boolean(field(check.body, 'Command/action')), `${check.id}: missing command/action`);
      if (result === 'passed' && kind === 'automated') expect(field(check.body, 'Exit code') === '0', `${check.id}: passing command needs exit code 0`);
      if (result === 'passed') expect(Boolean(field(check.body, 'Observed result')), `${check.id}: missing observed result`);
    }
  }
  const active = records.filter(r => !['pending', 'accepted', 'review_deferred'].includes(r.state));
  expect(active.length <= 1, 'More than one active milestone');
  const current = active[0];
  const progressPath = 'docs/PROGRESS.md';
  const progress = header(read(progressPath));
  const next = current ? 'none' : records.find(r => r.state === 'pending')?.id ?? 'none';
  const workflow = current ? ({ in_progress: 'in_progress', blocked: 'blocked', awaiting_review: 'awaiting_gate_review' })[current.state]
    : next === 'none' ? (records.some(r => r.state === 'review_deferred') ? 'awaiting_gate_review' : 'phase_complete') : 'awaiting_authorization';
  expect(field(progress, 'Active milestone') === (current?.id ?? 'none'), 'PROGRESS active milestone mismatch');
  expect(field(progress, 'Next milestone') === next, 'PROGRESS next milestone mismatch');
  expect(field(progress, 'Workflow state') === workflow, 'PROGRESS workflow state mismatch');
  const last = reference(progressPath, field(progress, 'Last session'), 'PROGRESS last session');
  expect(last?.file === sessions.at(-1), 'PROGRESS does not link latest session');

  const issues = clean(read('docs/tracking/ISSUES.md'));
  const issueHeads = [...issues.matchAll(/^## (ISS-\d+) — .+$/gm)];
  for (const [i, issue] of issueHeads.entries()) {
    const block = issues.slice(issue.index, issueHeads[i + 1]?.index ?? issues.length);
    if (field(block, 'State') !== 'open') continue;
    const blocking = field(block, 'Blocks gate') === 'yes' || ['critical', 'high'].includes(field(block, 'Severity'));
    if (blocking && current?.state === 'awaiting_review') {
      const applies = field(block, 'Milestone/task');
      expect(!applies.includes(current.id) && !new RegExp(`\\b${current.id[1]}\\d{2}\\b`).test(applies) && applies !== 'all', `${issue[1]}: blocking issue prevents gate review`);
    }
  }
  for (const [file, text] of files) {
    if (!file.endsWith('.md')) continue;
    expect((text.match(/^```/gm)?.length ?? 0) % 2 === 0, `${file}: unbalanced code fences`);
    const prose = clean(text).replace(/`[^`\n]*`/g, '');
    for (const link of prose.matchAll(/\[([^\]]+)\]\(([^)]+\.md(?:#[^)]+)?)\)/g)) {
      if (/^[a-z]+:/i.test(link[2]) || link[2].startsWith('/')) continue;
      reference(file, link[0], `${file} link`);
    }
  }
  return { errors, taskCount, verifiedCount, milestoneCount: records.length };
}

function fixture() {
  const files = new Map();
  let plan = '## 16. Milestone work breakdown for Luna\n\n';
  for (const id of ids) {
    const task = `${id[1]}01`;
    plan += `### ${id} — Fixture\n\n1. **${task}:** Requirement ${task}.\n\n**Gate:** Gate ${id}.\n\n`;
    files.set(milestonePath(id), `# ${id}\n\n- Milestone: ${id}\n- State: pending\n- Authorization: not_granted\n- Authorization evidence: none\n- Gate checks: not_run\n- Gate report: none\n- Gate acceptance evidence: none\n\n## Tasks\n\n### ${task}\n\n- State: pending\n- Evidence: none\n- Requirement: Requirement ${task}.\n\n## Gate source\n\nGate ${id}.\n\n## Gate checks\n\n### ${id}-G01\n\n- State: not_run\n- Evidence: none\n- Requirement: Check gate.\n`);
  }
  files.set(planPath, `${plan}## 17. Traceability and final acceptance\n`);
  files.set('docs/PROGRESS.md', '# Progress\n\n- Workflow state: awaiting_authorization\n- Active milestone: none\n- Next milestone: 1A\n- Last session: [S0001](tracking/sessions/S0001.md)\n');
  files.set('docs/tracking/ISSUES.md', '# Issues\n');
  files.set('docs/tracking/sessions/S0001.md', '# S0001\n\n- Session: S0001\n- Status: completed\n\n## Authorization\n\nSynthetic checker fixture; not real approval.\n\n## Checks\n\n### S0001-C01\n\n- Kind: automated\n- Command/action: fixture\n- Result: passed\n- Exit code: 0\n- Observed result: Synthetic pass for validator tests.\n');
  return files;
}

function selfTest() {
  assert.deepEqual(checkTracking(fixture()).errors, []);
  const verifiedFixture = () => {
    const files = fixture();
    files.set(milestonePath('1A'), files.get(milestonePath('1A'))
      .replace('- State: pending', '- State: in_progress')
      .replace('- Authorization: not_granted', '- Authorization: granted')
      .replace('- Authorization evidence: none', '- Authorization evidence: [S0001](../sessions/S0001.md#authorization)')
      .replace('### A01\n\n- State: pending\n- Evidence: none', '### A01\n\n- State: verified\n- Evidence: [S0001-C01](../sessions/S0001.md#s0001-c01)'));
    files.set('docs/PROGRESS.md', files.get('docs/PROGRESS.md')
      .replace('Workflow state: awaiting_authorization', 'Workflow state: in_progress')
      .replace('Active milestone: none', 'Active milestone: 1A')
      .replace('Next milestone: 1A', 'Next milestone: none'));
    return files;
  };
  assert.deepEqual(checkTracking(verifiedFixture()).errors, []);
  const deferredReviewFixture = () => {
    const files = verifiedFixture();
    files.set(milestonePath('1A'), files.get(milestonePath('1A'))
      .replace('- State: in_progress', '- State: review_deferred')
      .replace('- Gate checks: not_run', '- Gate checks: failing\n- Review deferral evidence: [S0001](../sessions/S0001.md#authorization)')
      .replace('- State: not_run\n- Evidence: none\n- Requirement: Check gate.', '- State: blocked\n- Evidence: [S0001-C01](../sessions/S0001.md#s0001-c01)\n- Requirement: Check gate.')
      .replace('### A01\n\n- State: verified', '### A01\n\n- State: verified'));
    files.set(milestonePath('1B'), files.get(milestonePath('1B'))
      .replace('- State: pending', '- State: in_progress')
      .replace('- Authorization: not_granted', '- Authorization: granted')
      .replace('- Authorization evidence: none', '- Authorization evidence: [S0001](../sessions/S0001.md#authorization)'));
    files.set('docs/PROGRESS.md', files.get('docs/PROGRESS.md')
      .replace('Workflow state: in_progress', 'Workflow state: in_progress')
      .replace('Active milestone: 1A', 'Active milestone: 1B'));
    return files;
  };
  assert.deepEqual(checkTracking(deferredReviewFixture()).errors, []);
  const cases = [
    ['task inventory', f => f.set(milestonePath('1A'), f.get(milestonePath('1A')).replace('### A01', '### A99'))],
    ['stale requirement', f => f.set(milestonePath('1A'), f.get(milestonePath('1A')).replace('Requirement A01.', 'Stale requirement.'))],
    ['unproved verification', f => f.set(milestonePath('1A'), f.get(milestonePath('1A')).replace('### A01\n\n- State: pending', '### A01\n\n- State: verified'))],
    ['skipped predecessor', f => f.set(milestonePath('1B'), f.get(milestonePath('1B')).replace('- State: pending', '- State: in_progress').replace('- Authorization: not_granted', '- Authorization: granted').replace('- Authorization evidence: none', '- Authorization evidence: [S0001](../sessions/S0001.md#authorization)'))],
    ['gate bypass', f => f.set(milestonePath('1A'), f.get(milestonePath('1A')).replace('- State: pending', '- State: accepted'))],
    ['stale summary', f => f.set('docs/PROGRESS.md', f.get('docs/PROGRESS.md').replace('Next milestone: 1A', 'Next milestone: 1B'))],
    ['missing evidence file', f => f.delete('docs/tracking/sessions/S0001.md')],
    ['invalid check result', f => f.set('docs/tracking/sessions/S0001.md', f.get('docs/tracking/sessions/S0001.md').replace('Result: passed', 'Result: assumed'))],
  ];
  for (const [name, mutate] of cases) {
    const files = fixture();
    mutate(files);
    assert.ok(checkTracking(files).errors.length > 0, `Failed to reject ${name}`);
  }
  const failedProof = verifiedFixture();
  failedProof.set('docs/tracking/sessions/S0001.md', failedProof.get('docs/tracking/sessions/S0001.md').replace('Result: passed', 'Result: failed'));
  assert.ok(checkTracking(failedProof).errors.some(e => e.includes('referenced check has not passed')));
  const missingAnchor = verifiedFixture();
  missingAnchor.set(milestonePath('1A'), missingAnchor.get(milestonePath('1A')).replace('#s0001-c01', '#s0001-c99'));
  assert.ok(checkTracking(missingAnchor).errors.some(e => e.includes('missing anchor')));
  console.log(`Tracking checker: ${cases.length + 5} self-tests passed.`);
}

function collect(directory = 'docs', files = new Map()) {
  for (const entry of readdirSync(path.join(root, directory), { withFileTypes: true })) {
    const file = `${directory}/${entry.name}`;
    if (entry.isDirectory()) collect(file, files);
    else if (entry.isFile() && entry.name.endsWith('.md')) files.set(file, readFileSync(path.join(root, file), 'utf8').replace(/\r\n/g, '\n'));
  }
  return files;
}

if (process.argv[2] === '--self-test') selfTest();
else if (process.argv.length > 2) {
  console.error('Usage: node scripts/check-tracking.mjs [--self-test]');
  process.exitCode = 1;
} else {
  const result = checkTracking(collect());
  if (result.errors.length) {
    console.error(result.errors.map(error => `- ${error}`).join('\n'));
    process.exitCode = 1;
  } else console.log(`Tracking valid: ${result.milestoneCount} milestones, ${result.taskCount} tasks, ${result.verifiedCount} verified. Human approval and product test execution are not authenticated by this check.`);
}
