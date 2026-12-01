#!/usr/bin/node

/**
 * Compute SonarQube-style coverage restricted to the lines changed on this branch.
 *
 * Replicates the "coverage on new code" figure: (covered lines + covered branches) /
 * (total lines + total branches) over only the added/changed lines of a file.
 *
 * Each file is measured against the report of the project it belongs to:
 *
 *   windows/**  -> windows/TestResults/coverage.cobertura.xml   (Cobertura)
 *   everything  -> starsky/starskytest/coverage-merge-sonarqube.xml
 *   else           (merged .NET + clientapp SonarQube generic report, see
 *                   starsky/build/Build.cs -> MergeCoverageFiles)
 *
 * Usage:
 *   node coverage-new-code.js                     all changed source files
 *   node coverage-new-code.js <path> [<path>..]   only these files
 *   node coverage-new-code.js --summary           skip the per-line detail
 *   node coverage-new-code.js --base=develop      diff against another base branch
 */

const {execFileSync} = require("child_process");
const {existsSync, readFileSync, statSync} = require("fs");
const {join, resolve} = require("path");

// this file lives in <repo>/starsky-tools/build-tools
const repoRoot = resolve(__dirname, "..", "..");

const defaultBase = "master";

/**
 * Where the coverage for a path comes from. The first source whose prefix matches wins, so the
 * catch-all backend source (empty prefix) must stay last.
 */
const sources = [
	{
		name: "windows",
		prefix: "windows/",
		format: "cobertura",
		path: join(repoRoot, "windows", "TestResults", "coverage.cobertura.xml"),
		generate:
			"cd windows && dotnet run --project starsky.Tests/starsky.Tests.csproj -- " +
			"--coverage --coverage-output-format cobertura " +
			"--coverage-output coverage.cobertura.xml --results-directory TestResults"
	},
	{
		name: "backend",
		prefix: "",
		format: "sonarqube",
		path: join(repoRoot, "starsky", "starskytest", "coverage-merge-sonarqube.xml"),
		generate: "cd starsky && ./build.sh --target CoverageReport"
	}
];

// only these kinds of file end up in the coverage report
const sourceFileRegex = /\.(cs|ts|tsx|js|jsx)$/;

// neither the test projects nor jest test/story files are measured, so listing them would
// only add noise to the default run
const testFileRegex =
	/(^|\/)(starskytest|starsky\.Tests|__tests__|__mocks__)\/|\.(test|spec|stories)\.[jt]sx?$/;

const xmlEntities = {amp: "&", lt: "<", gt: ">", quot: '"', apos: "'"};

function git(args) {
	return execFileSync("git", args, {cwd: repoRoot, encoding: "utf8"});
}

/**
 * New-side line numbers that the branch added or rewrote.
 */
function changedLines(relativePath, base) {
	const diff = git(["diff", `${base}...HEAD`, "--unified=0", "--", relativePath]);
	const lines = new Set();
	for (const raw of diff.split("\n")) {
		if (!raw.startsWith("@@")) {
			continue;
		}
		// @@ -12,4 +56,3 @@ optional context
		const newPart = raw.split("+")[1].split("@@")[0].trim();
		const [start, count] = newPart.includes(",")
			? newPart.split(",").map(Number)
			: [Number(newPart), 1];

		// a count of 0 is a pure deletion hunk, it has no new side lines
		for (let line = start; line < start + count; line++) {
			lines.add(line);
		}
	}
	return lines;
}

function decodeXml(value) {
	return value.replace(/&(#[xX]?[0-9a-fA-F]+|[a-zA-Z]+);/g, (entity, body) => {
		if (body.startsWith("#x") || body.startsWith("#X")) {
			return String.fromCodePoint(parseInt(body.slice(2), 16));
		}
		if (body.startsWith("#")) {
			return String.fromCodePoint(parseInt(body.slice(1), 10));
		}
		return xmlEntities[body] ?? entity;
	});
}

function attribute(attributes, name) {
	const match = attributes.match(new RegExp(`${name}="([^"]*)"`));
	return match ? match[1] : null;
}

function normalizePath(path) {
	return path.replaceAll("\\", "/");
}

/**
 * lineNumber -> {covered, coveredBranches, branchesToCover} for one repo relative file in a
 * SonarQube generic report.
 *
 * The report stores absolute paths, so files are matched on their repo relative
 * suffix instead; that keeps the tool working on CI runners and other checkouts.
 */
function sonarqubeCoverage(xml, relativePath) {
	const suffix = "/" + normalizePath(relativePath);
	const lines = new Map();
	const matchedFiles = new Set();

	const fileRegex = /<file path="([^"]*)"[^>]*>([\s\S]*?)<\/file>/g;
	let file;
	while ((file = fileRegex.exec(xml)) !== null) {
		const filePath = normalizePath(decodeXml(file[1]));
		if (!filePath.endsWith(suffix)) {
			continue;
		}
		matchedFiles.add(filePath);
		for (const line of file[2].matchAll(/<lineToCover\b([^>]*?)\/?>/g)) {
			lines.set(Number(attribute(line[1], "lineNumber")), {
				covered: attribute(line[1], "covered") === "true",
				coveredBranches: Number(attribute(line[1], "coveredBranches") ?? 0),
				branchesToCover: Number(attribute(line[1], "branchesToCover") ?? 0)
			});
		}
	}
	return {lines, matchedFiles};
}

/**
 * Same result for a Cobertura report (what the Windows test project writes).
 *
 * A source file appears once per class and the compiler adds classes for closures and async
 * state machines, so lines of every class with the file name are merged: covered if any hit,
 * and the widest branch counts. Only the class-level <lines> block is read; the per-method
 * blocks before it repeat the same lines.
 */
function coberturaCoverage(xml, relativePath) {
	const suffix = "/" + normalizePath(relativePath);
	const lines = new Map();
	const matchedFiles = new Set();

	const classRegex = /<class\b([^>]*)>([\s\S]*?)<\/class>/g;
	let cls;
	while ((cls = classRegex.exec(xml)) !== null) {
		const filePath = normalizePath(decodeXml(attribute(cls[1], "filename") ?? ""));
		if (!filePath.endsWith(suffix)) {
			continue;
		}
		matchedFiles.add(filePath);

		const methodsEnd = cls[2].lastIndexOf("</methods>");
		const afterMethods = methodsEnd < 0 ? cls[2] : cls[2].slice(methodsEnd + "</methods>".length);
		for (const line of afterMethods.matchAll(/<line\b([^>]*?)\/?>/g)) {
			const number = Number(attribute(line[1], "number"));
			const condition = (attribute(line[1], "condition-coverage") ?? "").match(/\((\d+)\/(\d+)\)/);
			const entry = {
				covered: Number(attribute(line[1], "hits") ?? 0) > 0,
				coveredBranches: condition ? Number(condition[1]) : 0,
				branchesToCover: condition ? Number(condition[2]) : 0
			};

			const existing = lines.get(number);
			lines.set(number, existing
				? {
					covered: existing.covered || entry.covered,
					coveredBranches: Math.max(existing.coveredBranches, entry.coveredBranches),
					branchesToCover: Math.max(existing.branchesToCover, entry.branchesToCover)
				}
				: entry);
		}
	}
	return {lines, matchedFiles};
}

function coverageForFile(source, xml, relativePath) {
	const {lines, matchedFiles} =
		source.format === "cobertura"
			? coberturaCoverage(xml, relativePath)
			: sonarqubeCoverage(xml, relativePath);

	// a bare file name such as "Program.cs" is a suffix of many files, so say so
	// instead of quietly reporting numbers for a file the caller did not mean
	if (matchedFiles.size > 1 && source.format === "sonarqube") {
		const shorterPaths = [...matchedFiles].map((path) => path.replace(`${normalizePath(repoRoot)}/`, ""));
		console.error(
			`! ${relativePath} matches ${matchedFiles.size} files in the coverage report, ` +
			`use a longer path: ${shorterPaths.join(", ")}`
		);
	}
	return lines;
}

function sourceFor(relativePath) {
	const path = normalizePath(relativePath);
	return sources.find((source) => path.startsWith(source.prefix));
}

/** Read each report once; null when it has not been generated. */
const loadedReports = new Map();

function loadReport(source) {
	if (!loadedReports.has(source.name)) {
		if (!existsSync(source.path)) {
			console.error(`✖ - Missing ${source.name} coverage report ${source.path}`);
			console.error(`    Generate it first: ${source.generate}`);
			loadedReports.set(source.name, null);
		} else {
			console.error(`  ${source.name} report generated ${statSync(source.path).mtime.toISOString()}`);
			loadedReports.set(source.name, readFileSync(source.path, "utf8"));
		}
	}
	return loadedReports.get(source.name);
}

function reportFile(relativePath, base, summary) {
	const source = sourceFor(relativePath);
	const xml = loadReport(source);
	if (xml === null) {
		return false;
	}

	const coverage = coverageForFile(source, xml, relativePath);
	const changed = changedLines(relativePath, base);

	const newLines = [...coverage.entries()]
		.filter(([lineNumber]) => changed.has(lineNumber))
		.sort((first, second) => first[0] - second[0]);

	const lineCount = newLines.length;
	const coveredLineCount = newLines.filter(([, line]) => line.covered).length;
	const branchCount = newLines.reduce((total, [, line]) => total + line.branchesToCover, 0);
	const coveredBranchCount = newLines.reduce((total, [, line]) => total + line.coveredBranches, 0);

	const total = lineCount + branchCount;
	const percentage = total === 0 ? 100 : ((coveredLineCount + coveredBranchCount) / total) * 100;

	// 0/0 is a vacuous 100%, so flag the two cases where that number means nothing
	let note = "";
	if (coverage.size === 0) {
		note = "   <-- not in coverage report (no executable code, excluded from coverage, or report is stale)";
	} else if (changed.size === 0) {
		note = `   <-- no changed lines vs ${base}`;
	}

	console.log(
		`${percentage.toFixed(2).padStart(6)}%  lines ${coveredLineCount}/${lineCount}  ` +
			`branches ${coveredBranchCount}/${branchCount}  ${relativePath}${note}`
	);

	if (!summary) {
		for (const [lineNumber, line] of newLines) {
			const branches = line.branchesToCover
				? ` branches ${line.coveredBranches}/${line.branchesToCover}`
				: "";
			const uncovered =
				line.covered && line.coveredBranches === line.branchesToCover ? "" : "   <-- uncovered";
			console.log(
				`        line ${String(lineNumber).padStart(4)}: ` +
					`covered=${String(line.covered).padEnd(5)}${branches}${uncovered}`
			);
		}
	}
	return true;
}

function changedSourceFiles(base) {
	return git(["diff", "--name-only", "--diff-filter=ACMR", `${base}...HEAD`])
		.split("\n")
		.map((line) => line.trim())
		.filter((line) => sourceFileRegex.test(line) && !testFileRegex.test(line));
}

function parseArguments() {
	const args = process.argv.slice(2);
	const baseArgument = args.find((argument) => argument.startsWith("--base="));
	return {
		summary: args.includes("--summary"),
		base: baseArgument ? baseArgument.slice("--base=".length) : defaultBase,
		paths: args.filter((argument) => !argument.startsWith("--"))
	};
}

function main() {
	const {summary, base, paths} = parseArguments();

	try {
		git(["rev-parse", "--verify", "--quiet", base]);
	} catch {
		console.error(`✖ - Unknown base branch or ref "${base}"`);
		process.exit(1);
	}

	const files = paths.length > 0 ? paths : changedSourceFiles(base);
	if (files.length === 0) {
		console.log(`No changed source files vs ${base}`);
		return;
	}

	// a missing report only skips the files that need it; the rest are still measured
	const results = files.map((relativePath) => reportFile(relativePath, base, summary));
	if (results.every((measured) => !measured)) {
		process.exit(1);
	}
}

main();
