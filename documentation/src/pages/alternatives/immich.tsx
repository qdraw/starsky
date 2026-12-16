import AlternativePage from "@site/src/components/AlternativePage";

export default function ImmichAlternative() {
  return (
    <AlternativePage
      title="Immich Alternative: Folder-based Photo Manager"
      description="Starsky is a lightweight, self-hosted photo manager under the MIT license that keeps tags in your files. Compare it with Immich: mobile apps, face recognition and more."
      path="/alternatives/immich"
      otherName="Immich"
      heading="Starsky as an alternative to Immich"
      intro={
        <p>
          Immich and Starsky are both self-hosted photo managers, but they focus on different things.
          Immich is built around automatic backup from your phone, with face recognition and smart
          search. Starsky is built around the photos you already have in folders: it keeps them in
          place, writes tags and locations into the files and groups RAW and JPEG pairs. Pick the one
          that matches how you work.
        </p>
      }
      chooseStarsky={[
        "Your photos already live in a folder structure that you want to keep",
        "You want tags, descriptions and locations stored in the files (IPTC/XMP), readable by other tools",
        "You shoot RAW and JPEG and want each pair shown as one photo",
        "You want fixing tools such as bulk rename by date, time zone shift and GPX geotagging",
        "You prefer the permissive MIT license, or want macOS and Windows desktop apps"
      ]}
      chooseOther={[
        "You want automatic backup of photos from your phone: Immich has Android and iOS apps, Starsky has no native mobile app",
        "You want face recognition and clustering: Starsky has no face recognition",
        "You want smart search on objects and content: Starsky searches tags, description, date, location and camera data"
      ]}
      rows={[
        {
          topic: "Main focus",
          other: "Backing up and browsing photos from phones, with machine-learning features",
          starsky: "Organizing existing folders of photos, with metadata in the files"
        },
        {
          topic: "Mobile apps",
          other: "Android and iOS apps with automatic backup",
          starsky: "No native app, the web interface works as a Progressive Web App"
        },
        {
          topic: "Face recognition",
          other: "Facial recognition and clustering",
          starsky: "Not available"
        },
        {
          topic: "Search",
          other: "Metadata, objects, faces and CLIP search",
          starsky: "Tags, description, date, location and camera data"
        },
        {
          topic: "Metadata",
          other: "Check the Immich documentation for how metadata is stored",
          starsky: "IPTC/XMP/EXIF written to your files; a rescan restores it after losing the database"
        },
        {
          topic: "RAW and JPEG pairs",
          other: "Check the Immich documentation",
          starsky: "Grouped in a stack by filename; all files stay on disk"
        },
        {
          topic: "Desktop apps",
          other: "Web interface",
          starsky: "Web interface plus macOS and Windows desktop apps"
        },
        {
          topic: "License",
          other: "AGPL-3.0",
          starsky: "MIT"
        },
        {
          topic: "AI agents",
          other: "-",
          starsky: "MCP server so tools such as Claude can search and tag your library"
        }
      ]}
      faqs={[
        {
          question: "Is Starsky an alternative to Immich?",
          answer:
            "For organizing photos in folders, yes. Both are self-hosted and free. If you mainly want automatic phone backup, face recognition and smart search, Immich fits better because Starsky has none of those."
        },
        {
          question: "Can I use Starsky and Immich together?",
          answer:
            "They can run side by side. A common setup is to let a phone backup tool collect photos into a folder and let Starsky organize that folder. Check that both do not write to the same files at the same time."
        },
        {
          question: "Does Starsky have a mobile app?",
          answer:
            "No native iOS or Android app. The web interface is a Progressive Web App that works in mobile browsers."
        },
        {
          question: "Which license does Starsky use?",
          answer: "Starsky is open source under the MIT license."
        }
      ]}
    />
  );
}
