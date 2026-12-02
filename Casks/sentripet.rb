cask "sentripet" do
  arch arm: "arm64", intel: "x64"

  version "2.8.0"
  sha256 arm:   "c5760b6d06961b0cf341a9f0b2bc1d486d547421c58ff0be9ed91410e734fb63",
         intel: "be7d0f5ff783f0b9b4cadf2a72b0ba6a1df7945474948b0438be614858754c8a"

  url "https://github.com/daven55663/SentriPet-AI/releases/download/v#{version}/SentriPet-#{version}-osx-#{arch}.zip"
  name "SentriPet"
  desc "Desktop pet that shows how much of your AI plan is left"
  homepage "https://github.com/daven55663/SentriPet-AI"

  livecheck do
    url :url
    strategy :github_latest
  end

  depends_on macos: :monterey

  app "SentriPet.app"

  # SentriPet is not signed with an Apple Developer ID (it is signed ad hoc), so macOS would refuse to open it
  # after the download; installing it through this tap is the approval (no quarantine flag to remove: fine too)
  postflight_steps do
    run "/usr/bin/xattr", args: ["-dr", "com.apple.quarantine", "{{appdir}}/SentriPet.app"], must_succeed: false
  end

  uninstall quit: "com.sentripet.app"

  zap trash: [
    "~/Library/Application Support/SentriPet",
    "~/Library/LaunchAgents/com.sentripet.app.plist",
  ]
end
