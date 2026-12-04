import Foundation
import Vision

guard CommandLine.arguments.count >= 3 else { exit(2) }
let request = VNRecognizeTextRequest()
request.recognitionLevel = .accurate
let supported = try request.supportedRecognitionLanguages()
let requested = Array(CommandLine.arguments.dropFirst(2))
request.recognitionLanguages = requested.filter { supported.contains($0) }
guard !request.recognitionLanguages.isEmpty else {
    FileHandle.standardError.write(Data("Requested recognition languages are unavailable\n".utf8))
    exit(3)
}
try VNImageRequestHandler(url: URL(fileURLWithPath: CommandLine.arguments[1])).perform([request])
let recognized: [[String: Any]] = (request.results ?? []).compactMap { row in
    guard let result = row.topCandidates(1).first else { return nil }
    let rect = row.boundingBox
    return ["text": result.string, "confidence": result.confidence,
            "x": rect.minX, "y": 1 - rect.maxY, "width": rect.width, "height": rect.height]
}
let output: [String: Any] = ["languages": request.recognitionLanguages, "lines": recognized]
let data = try JSONSerialization.data(withJSONObject: output, options: [.prettyPrinted, .sortedKeys])
FileHandle.standardOutput.write(data)
