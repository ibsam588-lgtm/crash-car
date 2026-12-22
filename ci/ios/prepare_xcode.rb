require 'fileutils'
require 'json'
require 'pathname'
require 'xcodeproj'

BUNDLE_ID = 'com.corsairlabs.crashCarElysian'
LEVELPLAY_KEY = '2a20f5dbd'
INTERSTITIAL_ID = '0kv9r4kg1ot93wfy'
SUPPORT_EMAIL = 'labscorsair@gmail.com'
SKADNETWORK_IDS = %w[
  su67r6k2v3.skadnetwork
  4dzt52r2t5.skadnetwork
  f38h382jlk.skadnetwork
  wzmmz9fp6w.skadnetwork
  gta9lk7p23.skadnetwork
  v9wttpbfk9.skadnetwork
  n38lu8286q.skadnetwork
].freeze
SOURCES = %w[
  CrashCarAppServices.swift
  CrashCarAdPrivacy.swift
  CrashCarAds.swift
  CrashCarForceUpdate.swift
].freeze
RESOURCES = %w[PrivacyInfo.xcprivacy storefront-regions.json THIRD_PARTY_NOTICES.md].freeze

abort 'Usage: prepare_xcode.rb PATH_TO_UNITY_XCODE_EXPORT' unless ARGV.length == 1

root = Pathname.new(ARGV[0]).expand_path
project_path = root.join('Unity-iPhone.xcodeproj')
plist_path = root.join('Info.plist')
abort 'Missing Unity iOS export or target plist' unless project_path.directory? && plist_path.file?
destination = root.join('CrashCarServices')
abort 'Use a fresh Unity export' if destination.exist?
project = Xcodeproj::Project.open(project_path)
app = project.targets.find { |target| target.name == 'Unity-iPhone' }
framework = project.targets.find { |target| target.name == 'UnityFramework' }
abort 'Missing the expected Unity iOS targets' unless app && framework
ios_team = ENV.fetch('IOS_APPLE_TEAM_ID', '')
provisioning_profile = ENV.fetch('CRASH_IOS_PROFILE_NAME', '')
signing_keychain = ENV.fetch('CRASH_IOS_KEYCHAIN_PATH', '')
if !provisioning_profile.empty? && !ios_team.match?(/\A[A-Z0-9]{10}\z/)
  abort 'Apple signing requires the team ID'
end
ads_enabled = ENV.fetch('CRASH_IOS_ENABLE_ADS', 'false') == 'true'
cmp_pcode = ENV.fetch('IOS_INMOBI_CMP_PCODE', '')
abort 'Set the iOS InMobi Choice PCode for an ads-enabled build' if ads_enabled && !cmp_pcode.match?(/\A[A-Za-z0-9_-]{5,64}\z/)
abort 'The Unity iOS icon is missing' unless File.file?(File.join(__dir__, 'AppIcon.png'))

FileUtils.mkdir(destination)
group = project.main_group.new_group('CrashCarServices', 'CrashCarServices')
SOURCES.each { |file| FileUtils.cp(File.join(__dir__, file), destination) }
RESOURCES.each do |file|
  source = file == 'THIRD_PARTY_NOTICES.md' ? File.join(__dir__, '../..', file) : File.join(__dir__, file)
  FileUtils.cp(source, destination)
end
framework.add_file_references(SOURCES.map { |file| group.new_file(file) })
app.add_resources(RESOURCES.map { |file| group.new_file(file) })

icon_catalogs = Dir.glob(root.join('**/AppIcon.appiconset').to_s)
abort 'Expected one Unity app icon catalog' unless icon_catalogs.length == 1
icon_catalog = Pathname.new(icon_catalogs.first)
FileUtils.cp(File.join(__dir__, 'AppIcon.png'), icon_catalog.join('CrashCarAppIcon.png'))
icon_manifest = {
  images: [{ filename: 'CrashCarAppIcon.png', idiom: 'universal', platform: 'ios', size: '1024x1024' }],
  info: { version: 1, author: 'xcode' }
}
File.write(icon_catalog.join('Contents.json'), JSON.pretty_generate(icon_manifest) + "\n")

app.build_configurations.each do |config|
  settings = config.build_settings
  settings['PRODUCT_BUNDLE_IDENTIFIER'] = BUNDLE_ID
  settings['ALWAYS_EMBED_SWIFT_STANDARD_LIBRARIES'] = 'YES'
  settings['ASSETCATALOG_COMPILER_APPICON_NAME'] = 'AppIcon'
  settings['IPHONEOS_DEPLOYMENT_TARGET'] = '17.0'
  settings['TARGETED_DEVICE_FAMILY'] = '1,2'
  next if provisioning_profile.empty?

  settings['CODE_SIGN_STYLE'] = 'Manual'
  settings['CODE_SIGN_IDENTITY'] = 'Apple Distribution'
  settings['CODE_SIGN_IDENTITY[sdk=iphoneos*]'] = 'Apple Distribution'
  settings['PROVISIONING_PROFILE_SPECIFIER'] = provisioning_profile
  settings['DEVELOPMENT_TEAM'] = ios_team
  abort 'The verified distribution keychain is missing' unless File.file?(signing_keychain)
  flags = settings.fetch('OTHER_CODE_SIGN_FLAGS', '$(inherited)')
  settings['OTHER_CODE_SIGN_FLAGS'] = [*flags, '--keychain', signing_keychain]
end
framework.build_configurations.each do |config|
  config.build_settings['IPHONEOS_DEPLOYMENT_TARGET'] = '17.0'
  config.build_settings['SWIFT_VERSION'] = '5.0'
  config.build_settings['CLANG_ENABLE_MODULES'] = 'YES'
  config.build_settings['CODE_SIGNING_ALLOWED'] = 'NO'
end

plist = Xcodeproj::Plist.read_from_path(plist_path)
abort 'Unexpected runtime location permissions in the Unity export' if plist.keys.any? { |key| key.start_with?('NSLocation') }
plist['CFBundleDisplayName'] = 'Crash Car: Elysian'
plist['ITSAppUsesNonExemptEncryption'] = false
plist['NSLocalNetworkUsageDescription'] = 'Race a friend on the same Wi-Fi network when you host or join a two-player race.'
plist['CrashCarAdsEnabled'] = ads_enabled
plist['CrashCarAdSupportEmail'] = SUPPORT_EMAIL
plist['LevelPlayAppKey'] = LEVELPLAY_KEY
plist['LevelPlayInterstitialAdUnitID'] = INTERSTITIAL_ID
plist['InMobiCMPPublisherCode'] = cmp_pcode if ads_enabled
plist['NSMotionUsageDescription'] = 'Crash Car: Elysian reads device motion to steer when you turn on Motion steering.'
plist['NSUserTrackingUsageDescription'] = 'With your permission, ad partners use your device identifier to personalize ads and measure their performance.'
plist['SKAdNetworkItems'] = SKADNETWORK_IDS.map { |id| { 'SKAdNetworkIdentifier' => id } }
plist['FacebookAutoLogAppEventsEnabled'] = false
plist['FacebookAdvertiserIDCollectionEnabled'] = false

FileUtils.cp(File.join(__dir__, 'Podfile'), root)
Xcodeproj::Plist.write_to_path(plist, plist_path)
project.save
