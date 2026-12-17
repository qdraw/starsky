#!/usr/bin/node

const fs = require("fs");
const path = require("path");
const {parseAndWrite} = require("./openapi");

const parentDirectory = path.join(__dirname, "..", "..");
const docsDirectory = path.join(__dirname, "..", "docs"); // /git/starsky/documentation/docs

function copyFileSync(input, to) {
	const inputPath = path.join(parentDirectory, input);

	const relativeParentInputFolder = path.dirname(to);

	if (relativeParentInputFolder !== ".") {
		const relativeParentInputFolderPath = path.join(
			docsDirectory,
			relativeParentInputFolder
		);
		fs.mkdirSync(relativeParentInputFolderPath, {recursive: true});
	}

	fs.copyFileSync(inputPath, path.join(docsDirectory, to));
}

function touchSync(to) {
	const filename = path.join(docsDirectory, to);

	const relativeParentInputFolder = path.dirname(to);

	if (relativeParentInputFolder !== ".") {
		const relativeParentInputFolderPath = path.join(
			docsDirectory,
			relativeParentInputFolder
		);
		fs.mkdirSync(relativeParentInputFolderPath, {recursive: true});
	}

	const time = new Date();
	try {
		fs.utimesSync(filename, time, time);
	} catch (e) {
		let fd = fs.openSync(filename, "a");
		fs.closeSync(fd);
	}
}

function writeFile(to, content) {
	const filename = path.join(docsDirectory, to);
	fs.writeFileSync(filename, content);
}

copyFileSync("history.md", "advanced-options/history.md");
copyFileSync("starsky/telemetry.md", "advanced-options/starsky/telemetry.md");

writeFile(
	"advanced-options/__do_not_edit_history_md",
	"This file is auto-copied from the repository root by documentation/scripts/prestart.js.\n" +
	"Do not edit it here — your changes will be overwritten the next time the docs site starts.\n" +
	"\n" +
	"Source files:\n" +
	"  history.md           -> advanced-options/history.md\n" +
	"  starsky/telemetry.md -> advanced-options/starsky/telemetry.md\n"
);

writeFile(
	"advanced-options/starsky/__do_not_edit_this__folder",
	"All files in this folder are auto-copied from starsky/ by documentation/scripts/prestart.js.\n" +
	"Do not edit them here — your changes will be overwritten the next time the docs site starts.\n" +
	"\n" +
	"Source root: starsky/\n"
);

writeFile(
	"advanced-options/starsky/_category_.json",
	JSON.stringify({
		label: "Applications Guide",
		position: 2,
		link: {
			type: "generated-index",
			description: "CLI tools/ Applications",
		},
	})
);

copyFileSync("starsky/readme.md", "advanced-options/starsky/readme.md");

copyFileSync("starsky/starsky/readme.md", "advanced-options/starsky/starsky/readme.md");

copyFileSync(
	"starsky/starsky.foundation.thumbnailgeneration/readme.md",
	"advanced-options/thumbnail-generation/readme.md"
);

writeFile(
	"advanced-options/thumbnail-generation/_category_.json",
	JSON.stringify({
		label: "Thumbnail Generation",
		position: 18
	})
);

writeFile(
	"advanced-options/thumbnail-generation/__do_not_edit_this__folder",
	"All files in this folder are auto-copied from starsky/starsky.foundation.thumbnailgeneration/ by documentation/scripts/prestart.js.\n" +
	"Do not edit them here — your changes will be overwritten the next time the docs site starts.\n" +
	"\n" +
	"Source files:\n" +
	"  starsky/starsky.foundation.thumbnailgeneration/readme.md                    -> advanced-options/thumbnail-generation/readme.md\n" +
	"  starsky/starsky.foundation.thumbnailgeneration/raw-embedded-preview-extraction.md -> advanced-options/thumbnail-generation/raw-embedded-preview-extraction.md\n" +
	"  starsky/starsky.foundation.thumbnailgeneration/heic-decoding.md                    -> advanced-options/thumbnail-generation/heic-decoding.md\n" +
	"  starsky/starsky.foundation.thumbnailgeneration/heic-format.md                      -> advanced-options/thumbnail-generation/heic-format.md\n" +
	"  starsky/starsky.foundation.thumbnailgeneration/raw-formats.md                      -> advanced-options/thumbnail-generation/raw-formats.md\n"
);

copyFileSync(
	"starsky/starsky.foundation.thumbnailgeneration/raw-embedded-preview-extraction.md",
	"advanced-options/thumbnail-generation/raw-embedded-preview-extraction.md"
);

copyFileSync(
	"starsky/starsky.foundation.thumbnailgeneration/heic-decoding.md",
	"advanced-options/thumbnail-generation/heic-decoding.md"
);

copyFileSync(
	"starsky/starsky.foundation.thumbnailgeneration/heic-format.md",
	"advanced-options/thumbnail-generation/heic-format.md"
);

copyFileSync(
	"starsky/starsky.foundation.thumbnailgeneration/raw-formats.md",
	"advanced-options/thumbnail-generation/raw-formats.md"
);

copyFileSync(
	"starsky/starsky/readme-docker-hub.md",
	"advanced-options/starsky/starsky/readme-docker-hub.md"
);

copyFileSync(
	"starsky/starsky/readme-docker-development.md",
	"advanced-options/starsky/starsky/readme-docker-development.md"
);

copyFileSync(
	"starsky/starsky/clientapp/readme.md",
	"advanced-options/starsky/starsky/clientapp/readme.md"
);
copyFileSync(
	"starsky/starskyimportercli/readme.md",
	"advanced-options/starsky/starskyimportercli/readme.md"
);
copyFileSync(
	"starsky/starskygeocli/readme.md",
	"advanced-options/starsky/starskygeocli/readme.md"
);
copyFileSync(
	"starsky/starskywebhtmlcli/readme.md",
	"advanced-options/starsky/starskywebhtmlcli/readme.md"
);
copyFileSync(
	"starsky/starskywebftpcli/readme.md",
	"advanced-options/starsky/starskywebftpcli/readme.md"
);
copyFileSync(
	"starsky/starskyadmincli/readme.md",
	"advanced-options/starsky/starskyadmincli/readme.md"
);
copyFileSync(
	"starsky/starskysynchronizecli/readme.md",
	"advanced-options/starsky/starskysynchronizecli/readme.md"
);

copyFileSync(
	"starsky/starskythumbnailcli/readme.md",
	"advanced-options/starsky/starskythumbnailcli/readme.md"
);

copyFileSync(
	"starsky/starskythumbnailmetacli/readme.md",
	"advanced-options/starsky/starskythumbnailmetacli/readme.md"
);

copyFileSync(
	"starsky/starskyfilehashcli/readme.md",
	"advanced-options/starsky/starskyfilehashcli/readme.md"
);

copyFileSync(
	"starsky/starskybusinesslogic/readme.md",
	"advanced-options/starsky/starskybusinesslogic/readme.md"
);

copyFileSync(
	"starsky/starskymountwatchercli/readme.md",
	"advanced-options/starsky/starskymountwatchercli/readme.md"
);

copyFileSync(
	"starsky/starskydemoseedcli/readme.md",
	"advanced-options/starsky/starskydemoseedcli/readme.md"
);

copyFileSync(
	"starsky/starskydependenciesdownloadcli/readme.md",
	"advanced-options/starsky/starskydependenciesdownloadcli/readme.md"
);

copyFileSync(
	"starsky/starskydemoseedcli/readme.md",
	"advanced-options/starsky/starskydemoseedcli/readme.md"
);

copyFileSync("readme-desktop.md", "advanced-options/readme-desktop.md");

// Mac CLIENT
copyFileSync("mac/readme.md", "advanced-options/mac/readme.md");
copyFileSync("mac/secrets-setup.md", "advanced-options/mac/secrets-setup.md");
copyFileSync("mac/SPEC.md", "advanced-options/mac/SPEC.md");
copyFileSync("mac/project.yml", "advanced-options/mac/project.yml");
copyFileSync("mac/ExportOptions.plist", "advanced-options/mac/ExportOptions.plist");
copyFileSync("mac/starsky/Info.plist", "advanced-options/mac/starsky/Info.plist");

writeFile(
	"advanced-options/mac/__do_not_edit_this__folder",
	"All files in this folder are auto-copied from mac/ by documentation/scripts/prestart.js.\n" +
	"Do not edit them here — your changes will be overwritten the next time the docs site starts.\n" +
	"\n" +
	"Source files:\n" +
	"  mac/readme.md          -> advanced-options/mac/readme.md\n" +
	"  mac/SPEC.md            -> advanced-options/mac/SPEC.md\n" +
	"  mac/secrets-setup.md   -> advanced-options/mac/secrets-setup.md\n" +
	"  mac/project.yml        -> advanced-options/mac/project.yml\n" +
	"  mac/starsky/Info.plist -> advanced-options/mac/starsky/Info.plist\n"
);

// PC client

copyFileSync("windows/readme.md", "advanced-options/windows/readme.md");
copyFileSync("windows/SPEC.md", "advanced-options/windows/SPEC.md");

writeFile(
	"advanced-options/windows/__do_not_edit_this__folder",
	"All files in this folder are auto-copied from windows/ by documentation/scripts/prestart.js.\n" +
	"Do not edit them here — your changes will be overwritten the next time the docs site starts.\n" +
	"\n" +
	"Source files:\n" +
	"  windows/readme.md -> advanced-options/windows/readme.md\n" +
	"  windows/SPEC.md   -> advanced-options/windows/SPEC.md\n"
);


copyFileSync("starsky/starskytest/readme.md", "advanced-options/starsky/starskytest/readme.md");

copyFileSync("starsky-tools/readme.md", "advanced-options/starsky-tools/readme.md");

writeFile(
	"advanced-options/starsky-tools/__do_not_edit_this__folder",
	"All files in this folder are auto-copied from starsky-tools/ by documentation/scripts/prestart.js.\n" +
	"Do not edit them here — your changes will be overwritten the next time the docs site starts.\n" +
	"\n" +
	"Source root: starsky-tools/\n"
);

copyFileSync(
	"starsky-tools/build-tools/readme.md",
	"advanced-options/starsky-tools/build-tools/readme.md"
);

copyFileSync(
	"starsky-tools/end2end/readme.md",
	"advanced-options/starsky-tools/end2end/readme.md"
);

copyFileSync(
	"starsky-tools/localtunnel/readme.md",
	"advanced-options/starsky-tools/localtunnel/readme.md"
);

copyFileSync("starsky-tools/mail/readme.md", "advanced-options/starsky-tools/mail/readme.md");

copyFileSync("starsky-tools/mock/readme.md", "advanced-options/starsky-tools/mock/readme.md");


copyFileSync(
	"starsky-tools/thumbnail/readme.md",
	"advanced-options/starsky-tools/thumbnail/readme.md"
);

copyFileSync(
	"starsky-tools/release-tools/readme.md",
	"advanced-options/starsky-tools/release-tools/readme.md"
);

copyFileSync(
	"starsky-tools/slack-notification/readme.md",
	"advanced-options/starsky-tools/slack-notification/readme.md"
);

writeFile(
	"developer-guide/contributing/__do_not_edit_this__folder",
	"All files in this folder are auto-copied from the repository root by documentation/scripts/prestart.js.\n" +
	"Do not edit them here — your changes will be overwritten the next time the docs site starts.\n" +
	"\n" +
	"Source files:\n" +
	"  CONTRIBUTING.md -> developer-guide/contributing/CONTRIBUTING.md\n" +
	"  SECURITY.md     -> developer-guide/contributing/SECURITY.md\n"
);

writeFile(
	"developer-guide/contributing/_category_.json",
	JSON.stringify({
		label: "Contributing",
		position: 8,
		link: {
			type: "generated-index",
			description: "contributing instructions"
		},
	})
);

copyFileSync(
	"CONTRIBUTING.md",
	"developer-guide/contributing/CONTRIBUTING.md"
);

copyFileSync(
	"SECURITY.md",
	"developer-guide/contributing/SECURITY.md"
);

copyFileSync(
	"PULL_REQUEST_TEMPLATE.md",
	"developer-guide/contributing/PULL_REQUEST_TEMPLATE.md"
);

copyFileSync(
	"HACKING.md",
	"developer-guide/contributing/HACKING.md"
);

// Copied pages come from files that are also read on GitHub, so SEO metadata (title, description,
// noindex) is added here instead of in the source files. Existing front matter keys win.
const seoMetadata = {
	"developer-guide/contributing/CONTRIBUTING.md": {
		title: "How to Contribute to Starsky",
		description: "How to contribute to Starsky: reporting bugs, suggesting features, security vulnerabilities and what to include in a pull request."
	},
	"developer-guide/contributing/HACKING.md": {
		title: "Hacking on Starsky: Developer Setup Guide",
		description: "Get started hacking on Starsky: set up the .NET backend and React client, run the tests and learn the project structure."
	},
	"developer-guide/contributing/SECURITY.md": {
		title: "Starsky Security Policy and Vulnerability Reporting",
		description: "Security policy for Starsky: supported versions and how to report a security vulnerability privately."
	},
	"developer-guide/contributing/PULL_REQUEST_TEMPLATE.md": {
		description: "The pull request template for Starsky with the checklist for unit tests, end-to-end tests and manual verification.",
		noindex: true
	},
	"advanced-options/thumbnail-generation/readme.md": {
		title: "Thumbnail Generation for Photos, RAW and Video",
		description: "Overview of the Starsky thumbnail generation logic: the thumbnail service, supported formats and the fallbacks used for photos, RAW and video."
	},
	"advanced-options/thumbnail-generation/heic-decoding.md": {
		title: "HEIC Thumbnails on Linux, Docker, macOS and Windows",
		description: "Create thumbnails for HEIC and HEIF photos from iPhone and Android on Linux, Docker, macOS and Windows with Starsky's built-in decoder."
	},
	"advanced-options/thumbnail-generation/heic-format.md": {
		description: "What is inside a HEIC/HEIF photo file and how Starsky decodes the container, tiles and metadata into pixels for thumbnails."
	},
	"advanced-options/thumbnail-generation/raw-embedded-preview-extraction.md": {
		title: "RAW Embedded JPEG Preview Extraction (CR2, ARW, NEF)",
		description: "How Starsky extracts embedded JPEG previews from RAW files such as Canon CR2, Sony ARW, Nikon NEF and Fujifilm RAF to build thumbnails fast."
	},
	"advanced-options/thumbnail-generation/raw-formats.md": {
		title: "How RAW Files Work and How Thumbnails Are Made",
		description: "What a RAW photo file contains and how Starsky makes thumbnails from it: embedded preview extraction or decoding the sensor data."
	}
};

function applySeoMetadata() {
	for (const [to, meta] of Object.entries(seoMetadata)) {
		const filename = path.join(docsDirectory, to);
		const content = fs.readFileSync(filename, {encoding: "utf8"}).replace(/^\uFEFF/, "").replace(/\r\n/g, "\n");

		let frontMatter = "";
		let body = content;
		if (content.startsWith("---\n")) {
			const end = content.indexOf("\n---", 3);
			frontMatter = content.substring(4, end);
			body = content.substring(end + 4).replace(/^\n/, "");
		}
		const hasKey = (key) => new RegExp(`^${key}:`, "m").test(frontMatter);

		const lines = [];
		if (meta.title && !hasKey("title")) {
			lines.push(`title: ${JSON.stringify(meta.title)}`);
			// keep the short H1 in the sidebar
			const h1 = /^# (.+?)\s*$/m.exec(body);
			if (h1 && !hasKey("sidebar_label")) lines.push(`sidebar_label: ${JSON.stringify(h1[1])}`);
		}
		if (meta.description && !hasKey("description")) {
			lines.push(`description: ${JSON.stringify(meta.description)}`);
		}

		if (meta.noindex) {
			body = 'import Head from "@docusaurus/Head";\n\n<Head>\n  <meta name="robots" content="noindex" />\n</Head>\n\n' + body;
		}
		const all = [frontMatter, ...lines].filter((l) => l !== "").join("\n");
		fs.writeFileSync(filename, `---\n${all}\n---\n\n${body}`);
	}
}

applySeoMetadata();

parseAndWrite();
