using MVC.BLL.Common;

namespace MVC.Tests.Common
{
    // Type and size + the file's first bytes (not just the extension)
    public class FileRulesTests
    {
        private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        private static readonly byte[] Jpg = { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        private static readonly byte[] Pdf = { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31 }; // %PDF-1

        private static FileUpload File(string name, byte[] bytes, long? length = null) =>
            new(new MemoryStream(bytes), name, "application/octet-stream", length ?? bytes.Length);

        [Fact]
        public void Real_png_and_jpg_photos_pass()
        {
            Assert.Null(FileRules.ValidatePhoto(File("me.png", Png)));
            Assert.Null(FileRules.ValidatePhoto(File("me.JPG", Jpg)));
        }

        [Fact]
        public void Photo_is_required()
        {
            Assert.NotNull(FileRules.ValidatePhoto(null));
        }

        [Fact]
        public void A_pdf_renamed_to_png_is_rejected()
        {
            Assert.NotNull(FileRules.ValidatePhoto(File("me.png", Pdf)));
        }

        [Fact]
        public void A_pdf_is_not_a_photo_but_is_a_document()
        {
            Assert.NotNull(FileRules.ValidatePhoto(File("cv.pdf", Pdf)));
            Assert.Null(FileRules.ValidateDocument(File("license.pdf", Pdf)));
        }

        [Fact]
        public void Too_large_files_are_rejected()
        {
            Assert.NotNull(FileRules.ValidatePhoto(File("big.png", Png, FileRules.MaxPhotoBytes + 1)));
            Assert.NotNull(FileRules.ValidateDocument(File("big.pdf", Pdf, FileRules.MaxDocumentBytes + 1)));
        }

        [Fact]
        public void Optional_image_accepts_no_file()
        {
            Assert.Null(FileRules.ValidateOptionalImage(null));
        }

        [Fact]
        public void The_stream_is_rewound_after_the_check()
        {
            var file = File("me.png", Png);
            FileRules.ValidatePhoto(file);
            Assert.Equal(0, file.Content.Position); // The file can still be saved from the start
        }
    }
}
