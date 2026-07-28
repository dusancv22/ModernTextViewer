using System;
using System.IO;
using System.Threading.Tasks;
using DocSharp.Binary.DocFileFormat;
using DocSharp.Binary.StructuredStorage.Reader;
using DocSharp.Binary.WordprocessingMLMapping;
using WordprocessingDocument = DocSharp.Binary.OpenXmlLib.WordprocessingML.WordprocessingDocument;
using WordprocessingDocumentType = DocSharp.Binary.OpenXmlLib.WordprocessingDocumentType;

namespace ModernTextViewer.src.Services
{
    /// <summary>
    /// Helper service for extracting readable text from legacy .doc (Word 97-2003) binary files.
    /// Uses DocSharp.Binary to convert the document to an in-memory .docx package,
    /// then reuses <see cref="DocxPreviewService"/> for text extraction.
    /// </summary>
    public static class DocPreviewService
    {
        /// <summary>
        /// Extracts plain text from a legacy .doc file.
        /// </summary>
        public static Task<string> LoadDocAsPlainTextAsync(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
                throw new ArgumentException("File path cannot be empty", nameof(filePath));

            // Conversion is CPU-bound; run on a background thread to keep the UI responsive.
            return Task.Run(() => ExtractPlainText(filePath));
        }

        private static string ExtractPlainText(string filePath)
        {
            if (!File.Exists(filePath))
                throw new FileNotFoundException("File not found", filePath);

            byte[] docxBytes;
            using (var reader = new StructuredStorageReader(filePath))
            {
                var doc = new WordDocument(reader);
                using var buffer = new MemoryStream();
                using (var docx = WordprocessingDocument.Create(buffer, WordprocessingDocumentType.Document))
                {
                    Converter.Convert(doc, docx);
                }
                docxBytes = buffer.ToArray();
            }

            using var docxStream = new MemoryStream(docxBytes);
            return DocxPreviewService.ExtractPlainTextFromStream(docxStream);
        }
    }
}
