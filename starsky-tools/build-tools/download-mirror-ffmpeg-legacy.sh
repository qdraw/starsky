#!/bin/bash

# for: starsky-dependencies

FFBINARIES_API="https://ffbinaries.com/api/v1/version/6.1"
OSX_ARM64_FILENAME="ffmpeg80arm.zip"
OSX_ARM64_URL="https://web.archive.org/web/20260320064136/https://www.osxexperts.net/"$OSX_ARM64_FILENAME
OSX_ARM64_NAME="osx-arm64"
SCRIPT_DIR="$( cd "$( dirname "${BASH_SOURCE[0]}" )" &> /dev/null && pwd )"
BINARY_FOLDERNAME="mirror/ffmpeg"
INDEX_FILE="index.json"
CHECK_FILES=("ffmpeg-linux-64.zip" "ffmpeg-linux-arm-64.zip" "ffmpeg-macos-64.zip" "ffmpeg-win-64.zip" $OSX_ARM64_FILENAME)

while [[ $# -gt 0 ]]; do
  case "$1" in
    --output)
      shift
      if [ -z "$1" ]; then
        echo "Missing value for --output"
        exit 1
      fi
      BINARY_FOLDERNAME="$1"
      ;;
    --help|-h)
      echo "Usage: $0 [--output <directory>]"
      echo "  --output <directory>   Output directory (default: mirror/ffmpeg)"
      echo "                         Relative paths resolve under \$SCRIPT_DIR"
      exit 0
      ;;
    *)
      echo "Unknown argument: $1"
      echo "Use --help to see available options."
      exit 1
      ;;
  esac
  shift
done

LAST_CHAR_SCRIPT_DIR=${SCRIPT_DIR:length-1:1}
[[ $LAST_CHAR_SCRIPT_DIR != "/" ]] && SCRIPT_DIR="$SCRIPT_DIR/"; :

LAST_CHAR_BINARY_FOLDERNAME=${BINARY_FOLDERNAME:length-1:1}
[[ $LAST_CHAR_BINARY_FOLDERNAME != "/" ]] && BINARY_FOLDERNAME="$BINARY_FOLDERNAME/"; :

if [[ "$BINARY_FOLDERNAME" = /* ]]; then
  OUTPUT_DIRECTORY="$BINARY_FOLDERNAME"
else
  OUTPUT_DIRECTORY="$SCRIPT_DIR$BINARY_FOLDERNAME"
fi

INDEX_FILE_PATH="$OUTPUT_DIRECTORY$INDEX_FILE"


# Fetch the JSON data
FFBINARIES_JSON=$(curl -s $FFBINARIES_API)

# Create a directory to store the binaries
echo "Cleaning up previous binaries... $OUTPUT_DIRECTORY"
rm -rf "$OUTPUT_DIRECTORY"
mkdir -p "$OUTPUT_DIRECTORY"
cd "$OUTPUT_DIRECTORY"

# Initialize JSON output
OUTPUT_JSON="{\"binaries\":["

ARCHITECTURES=$(echo "$FFBINARIES_JSON" | grep -o '"[^"]\+":{"ffmpeg"' | sed 's/"\([^"]\+\)".*/\1/')
BINARY_URLS=$(echo "$FFBINARIES_JSON" | grep -o '"ffmpeg":"[^"]*"' | sed 's/"ffmpeg":"//;s/"//')

MAP_ARCHITECTURE_NAME () {
  if [ "$1" == "windows-64" ]; then
    echo "win-x64"
  elif [ "$1" == "linux-64" ]; then
    echo "linux-x64"
  elif [ "$1" == "osx-64" ]; then
    echo "osx-x64"
  else
    echo $1
  fi
}

populate_array_from_variable() {
  local variable_content="$1"
  local array_name="$2"

  IFS=$'\n' read -rd '' -a temp_array <<< "$variable_content"
  eval "$array_name=(\"\${temp_array[@]}\")"
}

# Initialize arrays
ARCHITECTURES_ARRAY=()
BINARY_URLS_ARRAY=()

# Populate arrays using the function
populate_array_from_variable "$ARCHITECTURES" ARCHITECTURES_ARRAY
populate_array_from_variable "$BINARY_URLS" BINARY_URLS_ARRAY


for i in "${!ARCHITECTURES_ARRAY[@]}"; do

  ARCHITECTURE="${ARCHITECTURES_ARRAY[$i]}"
  # if ARCHITECTURE ends with ":{"ffmpeg replace it with "" remove quotes from the string
  ARCHITECTURE=$(echo $ARCHITECTURE | sed 's/:{"ffmpeg"//' | sed 's/"//g')
    
  # skip 32 bit linux (linux-32, linux-armel and linux-armhf)
  if [ "$ARCHITECTURE" == "linux-32" ] || [ "$ARCHITECTURE" == "linux-armel" ] || [ "$ARCHITECTURE" == "linux-armhf" ]; then
    continue
  fi
    
  echo "Processing architecture: $ARCHITECTURE..."
  
  URL="${BINARY_URLS_ARRAY[$i]}"

  # Extract architecture and URL
  FILENAME=$(basename "$URL")
  FILENAME_UPDATED=$(echo "$FILENAME" | sed -E "s/[-.]([0-9]+\.[0-9]+)[-.]/-/")

  CURRENT_ARCHITECTURE="$(MAP_ARCHITECTURE_NAME $ARCHITECTURE)"

  # Download the binary
  echo "Downloading $URL for $CURRENT_ARCHITECTURE [$FILENAME] $FILENAME_UPDATED..."
  curl -L -O "$URL"

  FILE_HASH=$(openssl dgst -sha256 "$FILENAME" | awk '{print $2}')

  mv "$FILENAME" "$FILENAME_UPDATED"

  # Add to output JSON
  OUTPUT_JSON="${OUTPUT_JSON}{\"architecture\":\"$CURRENT_ARCHITECTURE\",\"fileName\":\"$FILENAME_UPDATED\",\"sha256\":\"$FILE_HASH\"},"
done

# Add osx-arm64 explicitly
echo "Adding custom architecture $OSX_ARM64_NAME with URL $OSX_ARM64_URL..."
curl -L -O "$OSX_ARM64_URL"

OSX_ARM64_FILENAME=$(basename "$OSX_ARM64_URL")
OSX_ARM64_HASH=$(openssl dgst -sha256 "$OSX_ARM64_FILENAME" | awk '{print $2}')
OUTPUT_JSON="${OUTPUT_JSON}{\"architecture\":\"$OSX_ARM64_NAME\",\"fileName\":\"$OSX_ARM64_FILENAME\",\"sha256\":\"$OSX_ARM64_HASH\"},"

# Finalize JSON
OUTPUT_JSON="${OUTPUT_JSON%,}]}" # Remove trailing comma and close the JSON array

# Write JSON to file
echo "$OUTPUT_JSON" > $INDEX_FILE_PATH

echo "All ffmpeg binaries downloaded successfully."

if command -v node &> /dev/null
then
    node -e "console.log(JSON.stringify(JSON.parse(require('fs') \
          .readFileSync(process.argv[1])), null, 4));" "$INDEX_FILE_PATH" > "$INDEX_FILE_PATH.bak"
    mv "$INDEX_FILE_PATH.bak" "$INDEX_FILE_PATH"
else
    echo ""
    echo -e "\033[31mWarning: Node.js is not installed. Skipping JSON formatting.\033[0m"
    echo ""
fi

for CHECK_FILE in "${CHECK_FILES[@]}"; do
  if [ -f "$OUTPUT_DIRECTORY$CHECK_FILE" ] && [ "$(stat -c%s "$OUTPUT_DIRECTORY$CHECK_FILE" 2>/dev/null || stat -f%z "$OUTPUT_DIRECTORY$CHECK_FILE")" -gt 17874368 ]; then
    echo "✅ $CHECK_FILE exists and is larger than 17 MB."
  elif [ -f "$OUTPUT_DIRECTORY$CHECK_FILE" ]; then
    echo "⛌ FAIL -> $CHECK_FILE exists but is 17 MB or smaller."
    exit 1
  else
    echo "⛌ FAIL -> $CHECK_FILE does not exist."
    exit 1
  fi
done

echo "URLs with architectures saved to $INDEX_FILE_PATH"
