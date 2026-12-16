import AlternativePage from "@site/src/components/AlternativePage";

export default function GooglePhotosAlternative() {
  return (
    <AlternativePage
      title="Self-hosted Google Photos Alternative"
      description="Starsky is a free, open-source, self-hosted photo manager. Your photos stay in your own folders, with tags stored in the files. Compare it with Google Photos."
      path="/alternatives/google-photos"
      otherName="Google Photos"
      heading="A self-hosted alternative to Google Photos"
      intro={
        <p>
          Google Photos is convenient, but your photos live on Google&apos;s servers. Starsky is a
          free, open-source photo manager that runs on your own computer, NAS or server. Your photos
          stay in normal folders and your tags, descriptions and locations are written into the
          files themselves, so you are never locked in.
        </p>
      }
      chooseStarsky={[
        "You want your photos on your own hardware instead of a cloud service",
        "You want tags and descriptions stored in the files (IPTC/XMP), readable by other tools",
        "You shoot RAW and JPEG and want each pair shown as one photo",
        "You already have a folder structure that you want to keep",
        "You want a free, open-source (MIT) application"
      ]}
      chooseOther={[
        "You want automatic backup of photos straight from your phone: Starsky has no native mobile app, the web interface works as a Progressive Web App",
        "You want face recognition or AI search: Starsky has neither, metadata is added manually or with other tools",
        "You do not want to run or maintain a server"
      ]}
      rows={[
        {
          topic: "Where are your photos",
          other: "On Google's servers",
          starsky: "In folders on your own computer, NAS or server"
        },
        {
          topic: "Metadata",
          other: "Managed inside the service",
          starsky: "Written to IPTC/XMP/EXIF in your files. After losing the database, a rescan restores it"
        },
        {
          topic: "RAW and JPEG pairs",
          other: "Depends on the app and settings",
          starsky: "Grouped in a stack: one item, all files kept"
        },
        {
          topic: "Search",
          other: "Includes machine-learning search",
          starsky: "Search on tags, description, date, location and camera data"
        },
        {
          topic: "Geotagging",
          other: "Uses the location from your phone",
          starsky: "Edit locations on a map, sync GPX tracks, reverse lookup of the place name"
        },
        {
          topic: "Phone upload",
          other: "Native mobile apps",
          starsky: "Web app (PWA) and cloud import from a folder; no native mobile app"
        },
        {
          topic: "Price",
          other: "Free storage quota, paid plans for more",
          starsky: "Free and open source (MIT), you pay for your own hardware"
        },
        {
          topic: "Install",
          other: "Nothing to install",
          starsky: "Docker, Raspberry Pi, NAS, or the macOS and Windows desktop apps"
        },
        {
          topic: "AI agents",
          other: "-",
          starsky: "MCP server so tools such as Claude can search and tag your library"
        }
      ]}
      faqs={[
        {
          question: "Is Starsky a free alternative to Google Photos?",
          answer:
            "Yes. Starsky is free and open source under the MIT license. You do need your own computer, NAS or server to run it."
        },
        {
          question: "Can I move my photos from Google Photos to Starsky?",
          answer:
            "Starsky reads photos from a folder. Download your photos, for example with Google Takeout, put them in the storage folder or import them with the import feature. Starsky reads the IPTC, XMP and EXIF metadata that is in the files."
        },
        {
          question: "Does Starsky have a mobile app?",
          answer:
            "There is no native iOS or Android app. The web interface is a Progressive Web App that works in mobile browsers."
        },
        {
          question: "Does Starsky use AI or face recognition?",
          answer:
            "No. Tags and descriptions are added by you or by other tools and stored in the files. Starsky also has an MCP server, so an AI agent that you connect can search and suggest tags."
        },
        {
          question: "What happens to my photos if I stop using Starsky?",
          answer:
            "Nothing. Your photos are normal files in normal folders and the metadata is stored inside the files, so other photo tools can read it."
        }
      ]}
    />
  );
}
