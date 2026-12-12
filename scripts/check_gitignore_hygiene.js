#!/usr/bin/env node
/**
 * Gitignore hygiene audit — the single pattern list shared by the pre-commit
 * hook (.githooks/pre-commit) and CI (.github/workflows/ci.yml).
 *
 * WHY
 * ---
 * Generated output, diagnostics logs, signing keys and user-local state must
 * never be committed by accident. .gitignore is the first line of defence, but
 * a file that is NOT yet ignored can be staged with one careless `git add -A`,
 * and `--no-verify` bypasses the hook entirely. This script is the second
 * line: it refuses junk patterns at commit time and in CI, so a slip is caught
 * either way instead of quietly entering history.
 *
 * MODES
 * -----
 *   node scripts/check_gitignore_hygiene.js             staged files (hook) + untracked warnings
 *   node scripts/check_gitignore_hygiene.js --tracked   every tracked file (CI)
 *   node scripts/check_gitignore_hygiene.js --all       staged + tracked + untracked warnings
 *
 * Staged/tracked matches FAIL (exit 1). Untracked-but-not-ignored matches are
 * warnings only (exit 0): they are not being committed, but the user should
 * know their .gitignore has a hole before the next `git add -A`.
 *
 * Patterns are deliberately narrow (no false positives on legitimate sources):
 * build output, logs/temp, secrets/keys, package artefacts, coverage output,
 * diagnostics streams, and OS/IDE detritus. The one intentional exception is
 * the test-only signing fixture, whose private key exists solely to sign test
 * manifests and is documented as such in UpdatePipelineSecurityTests.cs.
 */
'use strict';

const { execFileSync } = require('node:child_process');

const JUNK_PATTERNS = [
  // Build output and generated artefacts
  /(^|\/)(bin|obj|TestResults|artifacts)\//i,
  /\.(nupkg|snupkg)$/i,
  /\.cov(erage)?\d*\.xml$/i,
  /\.cobertura\.xml$/i,
  // Logs, temp and backup detritus
  /\.(log|tmp|temp|bak|orig|rej|ndjson)$/i,
  /~$/,
  // Secrets and key material (test fixture exempted below)
  /\.(pem|key|pfx|p12|keystore)$/i,
  /(^|\/)\.env(\..*)?$/i,
  // Local signing-material backup (.secrets/ holds the release PFX + password;
  // the password .txt and .b64 copy match no extension rule above).
  /(^|\/)\.secrets\//i,
  /password/i,
  // Compiled binaries - this repo tracks none; releases are built, not committed
  /\.(dll|exe|msi|msix|appx)$/i,
  // Local databases and profiler/coverage state
  /\.(db|sqlite|sqlite3)$/i,
  // OS / IDE detritus
  /(^|\/)Thumbs\.db$/i,
  /(^|\/)\.DS_Store$/i,
  /(^|\/)desktop\.ini$/i,
  /(^|\/)\.vs\//i,
  /\.(user|suo|userosscache)$/i,
];

// Paths that match a pattern on purpose and must never be reported.
const EXEMPTIONS = [
  // Test-only ECDSA fixture: signs test manifests, never production. Its public
  // counterpart and the reasons are documented in UpdatePipelineSecurityTests.cs.
  'tests/Deltempo.Tests/Fixtures/test-update-signing-key.pem',
];

function gitLines(args) {
  const out = execFileSync('git', args, { encoding: 'utf8' });
  return out.split(/\r?\n/).map((l) => l.trim()).filter(Boolean);
}

function isJunk(file) {
  const normalized = file.replace(/\\/g, '/');
  if (EXEMPTIONS.some((e) => normalized.toLowerCase() === e.toLowerCase())) return false;
  return JUNK_PATTERNS.some((re) => re.test(normalized));
}

function findJunk(files) {
  return files.filter(isJunk);
}

function main() {
  const args = process.argv.slice(2);
  const checkTracked = args.includes('--tracked') || args.includes('--all');
  const checkStaged = !args.includes('--tracked') || args.includes('--all');

  let failed = false;

  if (checkStaged) {
    const staged = gitLines(['diff', '--cached', '--name-only', '--diff-filter=ACMR']);
    const bad = findJunk(staged);
    if (bad.length > 0) {
      failed = true;
      console.error('gitignore hygiene: refusing to commit junk-pattern files:');
      for (const f of bad) console.error(`  ${f}`);
      console.error('Add the pattern(s) to .gitignore (and unstage/delete the files), then retry.');
      console.error('Pattern list lives in scripts/check_gitignore_hygiene.js - keep exemptions explicit.');
    }
  }

  if (checkTracked) {
    const tracked = gitLines(['ls-files']);
    const bad = findJunk(tracked);
    if (bad.length > 0) {
      failed = true;
      console.error('gitignore hygiene: tracked files match junk patterns:');
      for (const f of bad) console.error(`  ${f}`);
      console.error('Remove them from the index (git rm --cached) and ignore the pattern.');
    }
  }

  if (!args.includes('--tracked')) {
    // Untracked and NOT ignored: not a commit failure, but a hole in .gitignore
    // that the next `git add -A` would swallow. Warn loudly, exit 0.
    const untracked = gitLines(['ls-files', '--others', '--exclude-standard']);
    const suspicious = findJunk(untracked);
    if (suspicious.length > 0) {
      console.error('gitignore hygiene WARNING: untracked files match junk patterns and are NOT gitignored:');
      for (const f of suspicious) console.error(`  ${f}`);
      console.error('Add them to .gitignore or delete them before the next commit.');
    }
  }

  if (!failed) console.log('gitignore hygiene: clean.');
  process.exit(failed ? 1 : 0);
}

main();
