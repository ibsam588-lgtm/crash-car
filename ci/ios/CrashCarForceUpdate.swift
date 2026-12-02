import StoreKit
import UIKit

@MainActor
final class CrashCarForceUpdate {
    private static let bundleIdentifier = "com.corsairlabs.crashCarElysian"
    private static let appStoreID = 6842121209
    private static let storePage = URL(string: "https://apps.apple.com/app/id6842121209")!
    private var currentCheck: Task<Void, Never>?
    private var lastCheck: Date?
    private var requiredVersion: String?
    private var retryPresentation: Task<Void, Never>?

    func foreground() {
        if requiredVersion != nil { presentRequirement() }
        guard currentCheck == nil, lastCheck.map({ Date().timeIntervalSince($0) >= 300 }) ?? true else { return }
        currentCheck = Task { [weak self] in await self?.check() }
    }

    private func check() async {
        defer { currentCheck = nil }
        guard let transaction = try? await AppTransaction.shared,
              case .verified(let verified) = transaction,
              verified.environment == .production,
              Bundle.main.bundleIdentifier == Self.bundleIdentifier,
              let installed = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String,
              let storefront = await Storefront.current,
              let resource = Bundle.main.url(forResource: "storefront-regions", withExtension: "json"),
              let regionsData = try? Data(contentsOf: resource),
              let regions = try? JSONDecoder().decode([String: String].self, from: regionsData),
              let country = regions[storefront.countryCode.uppercased()],
              let url = Self.lookupURL(country: country.lowercased()) else { return }

        lastCheck = Date()
        let request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 10)
        guard let (data, response) = try? await URLSession.shared.data(for: request),
              let http = response as? HTTPURLResponse,
              http.statusCode == 200, http.url == url, data.count <= 262_144,
              let catalog = try? JSONDecoder().decode(AppCatalog.self, from: data) else { return }

        requiredVersion = nil
        let os = ProcessInfo.processInfo.operatingSystemVersion
        let currentOS = "\(os.majorVersion).\(os.minorVersion).\(os.patchVersion)"
        if let listing = catalog.results.first(where: { $0.trackId == Self.appStoreID &&
            $0.bundleId == Self.bundleIdentifier && $0.kind == "software" }),
           let available = AppCatalog.version(listing.version),
           let local = AppCatalog.version(installed),
           let minimum = AppCatalog.version(listing.minimumOsVersion),
           let device = AppCatalog.version(currentOS),
           local.lexicographicallyPrecedes(available), !device.lexicographicallyPrecedes(minimum) {
            requiredVersion = listing.version
            presentRequirement()
        } else if let presented = CrashCarAppServices.rootController?.presentedViewController as? UIAlertController,
                  presented.view.accessibilityIdentifier == "crash-car-required-update" {
            presented.dismiss(animated: true)
        }
    }

    private static func lookupURL(country: String) -> URL? {
        guard country.utf8.count == 2, country.utf8.allSatisfy({ (97...122).contains($0) }) else { return nil }
        var components = URLComponents()
        components.scheme = "https"
        components.host = "itunes.apple.com"
        components.path = "/lookup"
        components.queryItems = [
            URLQueryItem(name: "id", value: String(appStoreID)),
            URLQueryItem(name: "entity", value: "software"),
            URLQueryItem(name: "country", value: country)
        ]
        return components.url
    }

    private func presentRequirement() {
        guard let version = requiredVersion, UIApplication.shared.applicationState == .active else { return }
        guard let controller = CrashCarAppServices.rootController else { schedulePresentation(); return }
        if let presented = controller.presentedViewController {
            if presented.view.accessibilityIdentifier != "crash-car-required-update" { schedulePresentation() }
            return
        }
        let alert = UIAlertController(title: "Update required",
            message: "Install Crash Car: Elysian \(version) from the App Store to continue.",
            preferredStyle: .alert)
        alert.view.accessibilityIdentifier = "crash-car-required-update"
        alert.addAction(UIAlertAction(title: "Update", style: .default) { [weak self] _ in
            UIApplication.shared.open(Self.storePage) { _ in self?.schedulePresentation() }
        })
        controller.present(alert, animated: true)
    }

    private func schedulePresentation() {
        guard retryPresentation == nil else { return }
        retryPresentation = Task { @MainActor [weak self] in
            try? await Task.sleep(for: .seconds(1))
            guard let self else { return }
            self.retryPresentation = nil
            self.presentRequirement()
        }
    }
}

private struct AppCatalog: Decodable {
    struct Listing: Decodable {
        let trackId: Int
        let bundleId: String
        let kind: String
        let version: String
        let minimumOsVersion: String
    }

    let results: [Listing]

    static func version(_ raw: String) -> [Int]? {
        let parts = raw.split(separator: ".", omittingEmptySubsequences: false)
        guard (1...3).contains(parts.count), parts.allSatisfy({ !$0.isEmpty && $0.utf8.allSatisfy { (48...57).contains($0) } }) else {
            return nil
        }
        let parsed = parts.compactMap { Int($0) }
        guard parsed.count == parts.count else { return nil }
        return parsed + Array(repeating: 0, count: 3 - parsed.count)
    }
}
