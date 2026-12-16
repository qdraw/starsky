import AlternativePage from "@site/src/components/AlternativePage";

export default function PhotoPrismAlternative() {
  return (
    <AlternativePage
      title="PhotoPrism Alternative: Folder-based Photo Manager"
      description="Starsky is a self-hosted, MIT-licensed photo manager with metadata stored in your files and RAW+JPEG stacks. Compare it with PhotoPrism: AI, face recognition and more."
      path="/alternatives/photoprism"
      otherName="PhotoPrism"
      heading="Starsky as an alternative to PhotoPrism"
      intro={
        <p>
          PhotoPrism and Starsky are both self-hosted photo managers with a web interface. PhotoPrism
          adds AI features such as automatic labels and face recognition. Starsky does not use AI: it
          focuses on tags, locations and descriptions that you control, stored inside your files, and
          on keeping RAW and JPEG together.
        </p>
      }
      chooseStarsky={[
        "You want metadata that you add yourself, stored in IPTC/XMP so other tools can read it",
        "You want RAW and JPEG pairs grouped as one photo, with all files kept on disk",
        "You want bulk tools: rename by date and time, time zone shift and GPX geotagging",
        "You want macOS and Windows desktop apps next to the server",
        "You prefer the permissive MIT license and a free project without paid tiers"
      ]}
      chooseOther={[
        "You want automatic labels based on picture content: Starsky has no AI tagging",
        "You want face recognition: Starsky has none",
        "You want the paid options that PhotoPrism offers through its membership tiers and editions"
      ]}
      rows={[
        {
          topic: "AI classification",
          other: "Labels pictures automatically based on content and location",
          starsky: "Not available, tags are added by you or by other tools"
        },
        {
          topic: "Face recognition",
          other: "Recognizes faces",
          starsky: "Not available"
        },
        {
          topic: "Metadata",
          other: "Extracts and merges metadata from Exif, XMP and other sources",
          starsky: "Reads and writes IPTC/XMP/EXIF in your files; a rescan restores it after losing the database"
        },
        {
          topic: "RAW and JPEG pairs",
          other: "Check the PhotoPrism documentation",
          starsky: "Grouped in a stack by filename; all files stay on disk"
        },
        {
          topic: "Mobile",
          other: "Progressive Web App",
          starsky: "Progressive Web App, no native mobile app"
        },
        {
          topic: "Install",
          other: "Docker, Raspberry Pi, Synology NAS, FreeBSD and more",
          starsky: "Docker, Raspberry Pi, NAS, FreeBSD, or the macOS and Windows desktop apps"
        },
        {
          topic: "License and editions",
          other: "AGPL, with paid membership tiers and editions",
          starsky: "MIT, one free edition"
        },
        {
          topic: "AI agents",
          other: "-",
          starsky: "MCP server so tools such as Claude can search and tag your library"
        }
      ]}
      faqs={[
        {
          question: "Is Starsky an alternative to PhotoPrism?",
          answer:
            "For organizing and searching your own tagged photos, yes. If you want automatic AI labels and face recognition, PhotoPrism offers them and Starsky does not."
        },
        {
          question: "Does Starsky use AI?",
          answer:
            "No. Tags and descriptions are added by you or by other tools. Starsky has an MCP server, so an AI agent that you connect can search your library and suggest tags."
        },
        {
          question: "Can Starsky use the metadata that PhotoPrism wrote?",
          answer:
            "Starsky reads IPTC, XMP and EXIF metadata from files and sidecar files. Metadata that is only stored in another application's database is not available to Starsky."
        },
        {
          question: "Is Starsky free?",
          answer: "Yes, Starsky is free and open source under the MIT license."
        }
      ]}
    />
  );
}
