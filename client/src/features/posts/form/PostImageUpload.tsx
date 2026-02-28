import { CloudUpload } from "@mui/icons-material";
import { Box, Typography } from "@mui/material";
import { useCallback, useEffect, useState } from "react";
import { useDropzone } from "react-dropzone";

export interface PostImageUploadPreviewProps {
  onFileSelect: (file: File | null) => void;
  initialUrl?: string | null;
  initialFile?: File | null;
}

export default function PostImageUploadPreview({
  onFileSelect,
  initialUrl = null,
  initialFile = null,
}: PostImageUploadPreviewProps) {
  const [selectedFile, setSelectedFile] = useState<File | null>(initialFile);

  const [previewUrl, setPreviewUrl] = useState<string>("");

  useEffect(() => {
    if (selectedFile) {
      const url = URL.createObjectURL(selectedFile);
      setPreviewUrl(url);
      return () => void URL.revokeObjectURL(url);
    }
    if (initialUrl) {
      setPreviewUrl(initialUrl);
      return;
    }
    setPreviewUrl("");
  }, [selectedFile, initialUrl]);

  useEffect(() => {
    onFileSelect(selectedFile);
  }, [selectedFile, onFileSelect]);

  const onDrop = useCallback((files: File[]) => {
    setSelectedFile(files.length ? files[0] : null);
  }, []);

  const { getRootProps, getInputProps, isDragActive } = useDropzone({
    onDrop,
    accept: { "image/*": [] },
    maxFiles: 1,
  });

  return (
    <Box>
      <Box
        {...getRootProps()}
        border="2px dashed rgba(0,0,0,0.2)"
        borderRadius={4}
        p={4}
        textAlign="center"
        sx={{
          cursor: "pointer",
          "&:hover": { backgroundColor: "rgba(0,0,0,0.02)" },
        }}
      >
        <input {...getInputProps()} />
        <CloudUpload fontSize="large" />
        <Typography mt={1}>
          {isDragActive
            ? "Drop the image here…"
            : "Drag & drop an image, or click to select"}
        </Typography>
      </Box>

      {previewUrl && (
        <Box mt={2} textAlign="center">
          <Typography variant="subtitle2">Preview:</Typography>
          <Box
            component="img"
            src={previewUrl}
            alt="Preview"
            sx={{
              maxWidth: "100%",
              maxHeight: 300,
              borderRadius: 2,
              boxShadow: 1,
            }}
          />
        </Box>
      )}
    </Box>
  );
}
