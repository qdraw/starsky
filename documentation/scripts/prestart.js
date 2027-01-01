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
			description: "The Starsky command-line tools and applications: web API, import, sync, geotagging, thumbnails and publishing.",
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
			description: "How to contribute to Starsky: development setup, pull requests and the security policy."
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
	"advanced-options/history.md": {
		title: "Starsky Release Notes and Changelog",
		description: "Starsky release notes: the features, changes and fixes in every version, including breaking changes to check before you upgrade."
	},
	"advanced-options/readme-desktop.md": {
		title: "Build the Starsky Desktop Applications",
		description: "How to build the native Starsky desktop applications from source, with platform-specific instructions for each operating system."
	},
	"advanced-options/starsky/readme.md": {
		title: "Run or Build Starsky from Source",
		description: "Ways to run Starsky: use the prebuilt binaries, run the Docker image, or compile the application yourself with or without Docker."
	},
	"advanced-options/starsky/telemetry.md": {
		title: "Anonymous Telemetry in Starsky",
		description: "What anonymous usage telemetry Starsky collects, why it is collected and how you can opt out of sharing any information."
	},
	"advanced-options/starsky/starsky/readme.md": {
		title: "Starsky Web API Application Settings",
		description: "Configure the Starsky web application with appsettings.json, environment variables and command-line arguments, and the order they are read."
	},
	"advanced-options/starsky/starsky/readme-docker-hub.md": {
		title: "Run Starsky from Docker Hub",
		description: "Run Starsky, the free photo-management tool, on your own server from the Docker Hub image and browse and search photos in your own cloud."
	},
	"advanced-options/starsky/starsky/readme-docker-development.md": {
		title: "Build Starsky with Docker for Development",
		description: "Clone the Starsky repository and build and run the application from source in a Docker container using Docker Compose."
	},
	"advanced-options/starsky/starsky/clientapp/readme.md": {
		title: "Starsky React Client App",
		description: "Develop the Starsky React front-end: available npm scripts, project structure, linting, formatting and known issues."
	},
	"advanced-options/starsky/starskytest/readme.md": {
		title: "Running the Starsky Unit Tests",
		description: "How to run the Starsky C# unit tests, which need no configuration or external services such as a running web server."
	},
	"advanced-options/starsky/starskyadmincli/readme.md": {
		title: "Starsky Admin CLI: Manage Accounts",
		description: "Manage Starsky user accounts from the command line with the Admin CLI, interactively or by passing the user name and password as arguments."
	},
	"advanced-options/starsky/starskybusinesslogic/readme.md": {
		title: "Starsky Feature Comparison and Business Logic",
		description: "Overview of the Starsky business logic with a feature comparison table showing what the photo manager does and does not support."
	},
	"advanced-options/starsky/starskydemoseedcli/readme.md": {
		title: "Starsky Demo Seed CLI",
		description: "Use the Demo Seed CLI to download demo photos into your storage folder and sync them to the database to set up a Starsky demo environment."
	},
	"advanced-options/starsky/starskydependenciesdownloadcli/readme.md": {
		title: "Starsky Dependencies Download CLI",
		description: "Download the external tools Starsky needs, such as ExifTool, FFmpeg, geo data and image optimisers, for one or more target platforms."
	},
	"advanced-options/starsky/starskyfilehashcli/readme.md": {
		title: "Starsky File Hash CLI",
		description: "Print the Starsky FileHash (base32 MD5) of files from the command line to look up a file or verify a port of the algorithm."
	},
	"advanced-options/starsky/starskygeocli/readme.md": {
		title: "Starsky Geo CLI: GPX Geotagging",
		description: "Geotag photos from a GPX track with the Starsky Geo CLI when your camera has no GPS, using the location history recorded by your phone."
	},
	"advanced-options/starsky/starskyimportercli/readme.md": {
		title: "Starsky Importer CLI: Import from SD Cards",
		description: "Import photos from an SD card or folder into your library with the Starsky Importer CLI, automatically sorted by the date they were taken."
	},
	"advanced-options/starsky/starskymountwatchercli/readme.md": {
		title: "Starsky Mount Watcher CLI: Automatic Import",
		description: "The Mount Watcher CLI detects when a camera card is mounted and starts the photo import into Starsky automatically in the background."
	},
	"advanced-options/starsky/starskysynchronizecli/readme.md": {
		title: "Starsky Synchronize CLI: Index Your Photos",
		description: "Manually synchronize the file system with the Starsky photo index database, or update a single file, from the command line."
	},
	"advanced-options/starsky/starskythumbnailcli/readme.md": {
		title: "Starsky Thumbnail CLI",
		description: "Generate photo thumbnails for a folder and remove unused ones with the Starsky Thumbnail CLI, for example as a cron task after bulk imports."
	},
	"advanced-options/starsky/starskythumbnailmetacli/readme.md": {
		title: "Starsky Thumbnail Meta CLI",
		description: "Create small thumbnails quickly from the Exif preview embedded in each photo, without decoding the full image."
	},
	"advanced-options/starsky/starskywebhtmlcli/readme.md": {
		title: "Starsky Web HTML CLI: Static Photo Galleries",
		description: "Generate resized web images and pre-rendered static HTML galleries for your blog with the Starsky Web HTML CLI and publish profiles."
	},
	"advanced-options/starsky/starskywebftpcli/readme.md": {
		title: "Starsky Web FTP CLI: Publish by FTP",
		description: "Upload a content package of static HTML and resized images to an FTP server with the Starsky Web FTP CLI."
	},
	"advanced-options/starsky-tools/readme.md": {
		title: "Starsky Tools: Helper Scripts",
		description: "Starsky Tools are optional helper scripts that you use alongside the Starsky application."
	},
	"advanced-options/starsky-tools/build-tools/readme.md": {
		description: "Node.js and PowerShell scripts that help build Starsky, such as keeping the application version the same across all projects."
	},
	"advanced-options/starsky-tools/release-tools/readme.md": {
		description: "Scripts that help release Starsky, including deprecated Azure DevOps tooling for automated end-to-end testing."
	},
	"advanced-options/starsky-tools/end2end/readme.md": {
		description: "Install and run the Starsky Cypress end-to-end tests, with the UI, with Docker Compose or configured with environment variables."
	},
	"advanced-options/starsky-tools/localtunnel/readme.md": {
		description: "Proxy your local Starsky front-end and .NET back-end with localtunnel to debug on mobile and remote devices."
	},
	"advanced-options/starsky-tools/mock/readme.md": {
		description: "The Starsky mock API simulates the back-end so you can develop and test the front-end without running the real services."
	},
	"advanced-options/starsky-tools/slack-notification/readme.md": {
		description: "The script that some Starsky pipelines use to send notifications to a Slack group."
	},
	"advanced-options/starsky-tools/thumbnail/readme.md": {
		description: "Generate thumbnails on a client computer for a Starsky server through the Web API, by date range, recent imports or search keyword."
	},
	"advanced-options/mac/readme.md": {
		description: "The native macOS Starsky desktop app: prerequisites and how to build, run and test it locally."
	},
	"advanced-options/mac/SPEC.md": {
		description: "Technical specification of the Starsky desktop app for macOS, built with Swift, AppKit and WKWebView."
	},
	"advanced-options/mac/secrets-setup.md": {
		description: "Set up Developer ID signing, notarization and the GitHub Actions secrets needed to release the Starsky macOS app."
	},
	"advanced-options/windows/readme.md": {
		description: "The native Windows Starsky desktop app, a WPF and WebView2 shell around the photo-management web application."
	},
	"advanced-options/windows/SPEC.md": {
		description: "Technical specification of the Starsky desktop app for Windows, built with .NET, WPF and WebView2."
	},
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
