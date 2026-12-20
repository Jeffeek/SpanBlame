#!/bin/bash

set -e

# ANSI color codes
CYAN='\033[0;36m'
GREEN='\033[0;32m'
YELLOW='\033[0;33m'
RED='\033[0;31m'
GRAY='\033[0;90m'
WHITE='\033[0;37m'
NC='\033[0m' # No Color

# Navigate to repository root (2 levels up from scripts/Release/)
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR/../.."

# Check if version parameter is provided
if [ -z "$1" ]; then
    echo -e "${RED}Error: Version parameter is required${NC}"
    echo -e "${YELLOW}Usage: ./Release.sh <version>${NC}"
    echo -e "${YELLOW}Examples: ./Release.sh 1.0.0, ./Release.sh 1.2.3-alpha, ./Release.sh 2.0.0-beta.1${NC}"
    exit 1
fi

VERSION="$1"

echo -e "${CYAN}======================================${NC}"
echo -e "${CYAN}  SpanBlame Release Script${NC}"
echo -e "${CYAN}======================================${NC}"
echo ""

# Validate version format (basic check for semver)
if ! [[ "$VERSION" =~ ^([0-9]+)\.([0-9]+)\.([0-9]+)(-[a-zA-Z0-9.]+)?$ ]]; then
    echo -e "${RED}Error: Invalid version format. Expected format: X.Y.Z or X.Y.Z-prerelease${NC}"
    echo -e "${YELLOW}Examples: 1.0.0, 1.2.3-alpha, 2.0.0-beta.1${NC}"
    exit 1
fi

# Extract major.minor from version
MAJOR="${BASH_REMATCH[1]}"
MINOR="${BASH_REMATCH[2]}"
PATCH="${BASH_REMATCH[3]}"
PRERELEASE="${BASH_REMATCH[4]}"

# Branch name uses major.minor.x pattern (e.g., release/1.0.x)
BRANCH_NAME="release/$MAJOR.$MINOR.x"
TAG_NAME="v$VERSION"

echo -e "${GREEN}Version:        $VERSION${NC}"
echo -e "${GREEN}Branch Pattern: $BRANCH_NAME (all $MAJOR.$MINOR.* patches)${NC}"
echo -e "${GREEN}Tag:            $TAG_NAME${NC}"
echo ""

# Check for uncommitted changes
echo -e "${YELLOW}Checking for uncommitted changes...${NC}"
STATUS=$(git status --porcelain)
if [ -n "$STATUS" ]; then
    echo -e "${RED}Error: You have uncommitted changes. Please commit or stash them first.${NC}"
    echo ""
    git status --short
    exit 1
fi

# Fetch latest from remote
echo -e "${YELLOW}Fetching latest changes from remote...${NC}"
git fetch origin

# Check if branch already exists locally
BRANCH_EXISTS=$(git branch --list "$BRANCH_NAME")
if [ -n "$BRANCH_EXISTS" ]; then
    echo -e "${YELLOW}Branch '$BRANCH_NAME' already exists locally. Switching to it...${NC}"
    git checkout "$BRANCH_NAME"
else
    # Check if branch exists on remote
    REMOTE_BRANCH_EXISTS=$(git branch -r --list "origin/$BRANCH_NAME")
    if [ -n "$REMOTE_BRANCH_EXISTS" ]; then
        echo -e "${YELLOW}Branch '$BRANCH_NAME' exists on remote. Checking it out...${NC}"
        git checkout -b "$BRANCH_NAME" "origin/$BRANCH_NAME"
    else
        echo -e "${YELLOW}Creating new branch '$BRANCH_NAME' from current branch...${NC}"
        git checkout -b "$BRANCH_NAME"
    fi
fi

# Check if tag already exists
TAG_EXISTS=$(git tag --list "$TAG_NAME")
if [ -n "$TAG_EXISTS" ]; then
    echo -e "${RED}Error: Tag '$TAG_NAME' already exists!${NC}"
    echo -e "${YELLOW}If you want to re-release, delete the tag first:${NC}"
    echo -e "${YELLOW}  git tag -d $TAG_NAME${NC}"
    echo -e "${YELLOW}  git push origin :refs/tags/$TAG_NAME${NC}"
    exit 1
fi

# Update all version references
echo ""
echo -e "${CYAN}======================================${NC}"
echo -e "${CYAN}  Updating Version References${NC}"
echo -e "${CYAN}======================================${NC}"
echo ""

# Update all .csproj files
echo -e "${YELLOW}Updating .csproj files...${NC}"
find src -name "SpanBlame.csproj" -type f | while read -r file; do
    sed -i "s|<Version>[0-9.]\+\(-[a-zA-Z0-9.]\+\)\?</Version>|<Version>$VERSION</Version>|g" "$file"
    echo -e "${GRAY}  Updated: $(basename "$file")${NC}"
done

echo ""
echo -e "${YELLOW}Validating version consistency...${NC}"

# Validate all .csproj versions match
VERSION_MISMATCHES=()
while IFS= read -r file; do
    FILE_VERSION=$(grep -oP '<Version>\K[0-9.]+(-[a-zA-Z0-9.]+)?' "$file")
    if [ "$FILE_VERSION" != "$VERSION" ]; then
        VERSION_MISMATCHES+=("$(basename "$file"): $FILE_VERSION")
    fi
done < <(find src -name "SpanBlame.csproj" -type f)

if [ ${#VERSION_MISMATCHES[@]} -gt 0 ]; then
    echo -e "${RED}Error: Version mismatches detected!${NC}"
    printf '%s\n' "${VERSION_MISMATCHES[@]}" | while read -r mismatch; do
        echo -e "${RED}  $mismatch${NC}"
    done
    exit 1
fi

echo -e "${GREEN}  All versions synchronized to $VERSION${NC}"
echo ""

# Commit version changes
echo -e "${YELLOW}Committing version changes...${NC}"
git add src/*/SpanBlame.csproj
git commit -m "chore: bump version to $VERSION"

echo -e "${GREEN}  Version bump committed${NC}"
echo ""

# Get current commit information
echo ""
echo -e "${CYAN}======================================${NC}"
echo -e "${CYAN}  Release Information${NC}"
echo -e "${CYAN}======================================${NC}"
echo ""

COMMIT_HASH=$(git rev-parse --short HEAD)
COMMIT_HASH_FULL=$(git rev-parse HEAD)
COMMIT_AUTHOR=$(git log -1 --format='%an <%ae>')
COMMIT_DATE=$(git log -1 --format='%ci')
COMMIT_MESSAGE=$(git log -1 --format='%s')
COMMIT_BODY=$(git log -1 --format='%b')
CURRENT_BRANCH=$(git branch --show-current)
REMOTE_URL=$(git config --get remote.origin.url)

echo -e "${YELLOW}Version:        ${WHITE}$VERSION${NC}"
echo -e "${YELLOW}Tag:            ${WHITE}$TAG_NAME${NC}"
echo -e "${YELLOW}Branch:         ${WHITE}$BRANCH_NAME${NC}"
echo -e "${YELLOW}Current Branch: ${WHITE}$CURRENT_BRANCH${NC}"
echo ""
echo -e "${YELLOW}Commit Hash:    ${GRAY}$COMMIT_HASH ($COMMIT_HASH_FULL)${NC}"
echo -e "${YELLOW}Commit Author:  ${WHITE}$COMMIT_AUTHOR${NC}"
echo -e "${YELLOW}Commit Date:    ${WHITE}$COMMIT_DATE${NC}"
echo ""
echo -e "${YELLOW}Commit Message:${NC}"
echo -e "${WHITE}  $COMMIT_MESSAGE${NC}"

if [ -n "$(echo "$COMMIT_BODY" | tr -d '[:space:]')" ]; then
    echo ""
    echo -e "${YELLOW}Commit Body:${NC}"
    echo "$COMMIT_BODY" | while IFS= read -r line; do
        echo -e "${GRAY}  $line${NC}"
    done
fi

echo ""
echo -e "${YELLOW}Repository:     ${WHITE}$REMOTE_URL${NC}"
echo ""
echo -e "${CYAN}======================================${NC}"
echo ""

echo -e "${YELLOW}This will:${NC}"
echo -e "${GRAY}  1. Create tag '$TAG_NAME' on commit $COMMIT_HASH${NC}"
echo -e "${GRAY}  2. Push branch '$BRANCH_NAME' to origin${NC}"
echo -e "${GRAY}  3. Push tag '$TAG_NAME' to origin${NC}"
echo -e "${GRAY}  4. Trigger GitHub Actions release workflow${NC}"
echo -e "${GRAY}  5. Publish NuGet package to nuget.org${NC}"
echo ""

# Ask for confirmation
echo -ne "${YELLOW}Do you want to proceed with the release? ${CYAN}[y/N]: ${NC}"
read -r CONFIRMATION

if [ "$CONFIRMATION" != "y" ] && [ "$CONFIRMATION" != "Y" ]; then
    echo ""
    echo -e "${YELLOW}Release cancelled by user.${NC}"
    echo ""
    exit 0
fi

# Create tag
echo ""
echo -e "${YELLOW}Creating tag '$TAG_NAME'...${NC}"
git tag -a "$TAG_NAME" -m "Release $VERSION"

# Push branch
echo -e "${YELLOW}Pushing branch '$BRANCH_NAME' to origin...${NC}"
git push -u origin "$BRANCH_NAME"

# Push tag
echo -e "${YELLOW}Pushing tag '$TAG_NAME' to origin...${NC}"
git push origin "$TAG_NAME"

echo ""
echo -e "${GREEN}======================================${NC}"
echo -e "${GREEN}  Release process completed!${NC}"
echo -e "${GREEN}======================================${NC}"
echo ""
echo -e "${GREEN}Branch '$BRANCH_NAME' and tag '$TAG_NAME' have been pushed to origin.${NC}"
echo -e "${GREEN}The GitHub Actions workflow should now build and publish the package.${NC}"
echo ""
echo -e "${YELLOW}Monitor the workflow at:${NC}"
echo -e "${CYAN}  https://github.com/Jeffeek/SpanBlame/actions${NC}"
echo ""
