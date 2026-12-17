import AlternativePage from "@site/src/components/AlternativePage";

export default function LightroomAlternative() {
  return (
    <AlternativePage
      title="Lightroom Alternative for Photo Organizing"
      description="Starsky is a free, open-source photo organizer: tag, search, geotag and manage RAW and JPEG with metadata stored in your files. Compare it with Adobe Lightroom."
      path="/alternatives/lightroom"
      otherName="Adobe Lightroom"
      heading="A free Lightroom alternative for organizing photos"
      intro={
        <p>
          Lightroom combines editing and organizing. If you mostly need the organizing part (tagging,
          searching, geotagging, keeping RAW and JPEG together) Starsky does that without a
          subscription. It is free, open source and keeps your metadata in the files, so there is no
          catalog to get locked into. Starsky does not develop RAW files or edit pixels; use it next
          to the editor of your choice.
        </p>
      }
      chooseStarsky={[
        "You mainly need to organize, tag and find photos, not edit them",
        "You want metadata in IPTC/XMP so it works in any editor",
        "You want a library on a server or NAS that you can open from any browser",
        "You want to avoid a subscription and a proprietary catalog",
        "You want to batch fix capture times, time zones and file names"
      ]}
      chooseOther={[
        "You want to develop RAW files and edit images: Starsky does not edit pixels",
        "You use Lightroom presets, masks or the Adobe cloud sync",
        "You want face recognition or AI search: Starsky has neither"
      ]}
      rows={[
        {
          topic: "Main purpose",
          other: "Editing and organizing",
          starsky: "Organizing: tags, search, geotagging, stacks, export and publish"
        },
        {
          topic: "Catalog",
          other: "Lightroom catalog or Adobe cloud",
          starsky: "A database that can be rebuilt: metadata lives in the files"
        },
        {
          topic: "Metadata standard",
          other: "XMP, optionally written to files",
          starsky: "IPTC/XMP/EXIF read and written, including sidecar .xmp files"
        },
        {
          topic: "RAW and JPEG pairs",
          other: "Supported",
          starsky: "Grouped in a stack by filename"
        },
        {
          topic: "RAW support",
          other: "Develop and edit RAW",
          starsky: "RAW previews and thumbnails, no developing or editing"
        },
        {
          topic: "Open in an editor",
          other: "Built in",
          starsky: "Open the selected files in your default desktop editor"
        },
        {
          topic: "Bulk tools",
          other: "Sync settings and batch edit",
          starsky: "Bulk tags, rename by date and time, time zone shift, GPX geotagging"
        },
        {
          topic: "Price",
          other: "Subscription",
          starsky: "Free and open source (MIT)"
        }
      ]}
      faqs={[
        {
          question: "Is Starsky a replacement for Lightroom?",
          answer:
            "For organizing, often yes. For editing, no: Starsky does not develop RAW files or edit pixels. Many people use Starsky to organize and tag, and open the photos in their editor when needed."
        },
        {
          question: "Does Starsky read my Lightroom keywords?",
          answer:
            "Starsky reads IPTC and XMP metadata in your files and in .xmp sidecar files. Keywords that Lightroom has written to the files or to sidecars are shown in Starsky. Check the metadata documentation for the supported fields."
        },
        {
          question: "Can Starsky handle RAW files?",
          answer:
            "Yes for organizing: it creates thumbnails and previews for RAW files and groups a RAW with its JPEG. It does not develop RAW files."
        },
        {
          question: "Does Starsky need a subscription?",
          answer: "No. Starsky is free and open source under the MIT license."
        }
      ]}
    />
  );
}
