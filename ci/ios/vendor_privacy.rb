require 'digest'
require 'fileutils'
require 'open3'
require 'pathname'
require 'xcodeproj'

MANIFEST_SHA256 = {
  'ChartboostSDK' => 'db87687fdcbd1436c23043f40254a0830207fd52e57553d8fef07d34d37e6b56',
  'InMobiSDK' => 'd15e81dc1015c780149164587b506062e4927004b88f92758930a1cfc12c80e9',
  'InMobiCMP' => '61f64d2d0609fa6700cfcbd0ce426fa43fd81be2397967e765830bc674405192'
}.freeze

abort 'Usage: vendor_privacy.rb PATH_TO_PREPARED_XCODE_EXPORT' unless ARGV.length == 1

root = Pathname.new(ARGV[0]).expand_path
project = Xcodeproj::Project.open(root.join('Unity-iPhone.xcodeproj'))
app = project.targets.find { |target| target.name == 'Unity-iPhone' }
services = project.main_group.groups.find { |group| group.name == 'CrashCarServices' }
abort 'Prepare the Unity iOS target first' unless app && services

embed = app.new_copy_files_build_phase('Embed vendor device frameworks')
embed.dst_subfolder_spec = '10'
app.build_configurations.each do |configuration|
  settings = configuration.build_settings
  existing = settings.fetch('LD_RUNPATH_SEARCH_PATHS', '$(inherited)')
  settings['LD_RUNPATH_SEARCH_PATHS'] = [*existing, '@executable_path/Frameworks'].uniq
end

frameworks = Dir.glob(root.join('Pods', '**', '*.xcframework', 'ios-arm64', '*.framework').to_s)
dynamic_frameworks = frameworks.map { |path| Pathname.new(path) }.select do |framework|
  executable = framework.join(framework.basename('.framework'))
  next false if executable.binread(8) == "!<arch>\n"

  header, status = Open3.capture2('xcrun', 'otool', '-hv', executable.to_s)
  abort "Cannot inspect device framework #{framework.basename}" unless status.success?
  header.match?(/\bDYLIB\b/)
end
groups = dynamic_frameworks.group_by(&:basename)
abort 'Ambiguous CocoaPods device framework slices' if groups.values.any? { |paths| paths.length != 1 }
missing = %w[InMobiSDK InMobiCMP FBAudienceNetwork].reject { |sdk| groups.key?(Pathname.new("#{sdk}.framework")) }
abort "Missing dynamic device frameworks: #{missing.join(', ')}" unless missing.empty?

dynamic_frameworks.sort.each do |framework|
  relative = framework.relative_path_from(root.join('CrashCarServices'))
  reference = services.new_file(relative.to_s)
  reference.name = framework.basename.to_s
  entry = embed.add_file_reference(reference, true)
  entry.settings = { 'ATTRIBUTES' => %w[CodeSignOnCopy RemoveHeadersOnCopy] }
end
puts "Embedding device frameworks: #{groups.keys.map(&:to_s).sort.join(', ')}"

MANIFEST_SHA256.each do |sdk, expected_sha|
  paths = Dir.glob(root.join('Pods', sdk, '**', "#{sdk}.xcframework", 'ios-arm64',
                             "#{sdk}.framework", 'PrivacyInfo.xcprivacy').to_s)
  abort "Expected one iOS device privacy manifest from #{sdk}" unless paths.length == 1
  source = paths.first
  abort "Unexpected vendor privacy manifest for #{sdk}" unless Digest::SHA256.file(source).hexdigest == expected_sha

  next if sdk != 'ChartboostSDK'

  # Chartboost is a static library. Its original declaration is retained in a separate resource bundle.
  name = "#{sdk}PrivacyInfo.bundle"
  bundle = root.join('CrashCarServices', name)
  FileUtils.mkdir(bundle)
  FileUtils.cp(source, bundle.join('PrivacyInfo.xcprivacy'))
  Xcodeproj::Plist.write_to_path({
    'CFBundleIdentifier' => "com.corsairlabs.crashCarElysian.privacy.#{sdk}",
    'CFBundleInfoDictionaryVersion' => '6.0',
    'CFBundleName' => "#{sdk}PrivacyInfo",
    'CFBundlePackageType' => 'BNDL',
    'CFBundleVersion' => '1'
  }, bundle.join('Info.plist'))
  reference = services.new_file(name)
  reference.last_known_file_type = 'folder'
  app.add_resources([reference])
end

project.save
