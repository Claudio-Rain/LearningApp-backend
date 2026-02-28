import { CloudUpload } from "@mui/icons-material";
import { Box, Button, Grid2, Typography } from "@mui/material";
import { useCallback, useEffect, useRef, useState } from "react";
import { useDropzone } from "react-dropzone";
import Cropper, { ReactCropperElement } from "react-cropper";
import "cropperjs/dist/cropper.css";

type Props = {
  uploadPhoto: (file: Blob) => void;
  loading: boolean;
  disableResize?: boolean;
};

export default function PhotoUploadWidget({
  uploadPhoto,
  loading,
  disableResize = false,
}: Props) {
  const [files, setFiles] = useState<(File & { preview: string })[]>([]);
  const cropperRef = useRef<ReactCropperElement>(null);

  useEffect(() => {
    return () => {
      files.forEach((file) => URL.revokeObjectURL(file.preview));
    };
  }, [files]);

  const onDrop = useCallback((acceptedFiles: File[]) => {
    setFiles(
      acceptedFiles.map((file) =>
        Object.assign(file, { preview: URL.createObjectURL(file) })
      )
    );
  }, []);

  const onCrop = useCallback(() => {
    if (disableResize) {
      // skip cropping; just upload the original file
      uploadPhoto(files[0] as Blob);
    } else {
      const cropper = cropperRef.current?.cropper;
      cropper?.getCroppedCanvas().toBlob((blob) => {
        if (blob) uploadPhoto(blob);
      });
    }
  }, [uploadPhoto, files, disableResize]);

  const { getRootProps, getInputProps, isDragActive } = useDropzone({ onDrop });

  const previewStep = disableResize ? 2 : 3;

  return (
    <Grid2 container spacing={3}>
      {/* Step 1 – always shown */}
      <Grid2 sx={{ xs: disableResize ? 6 : 4 }}>
        <Typography variant="overline" color="secondary">
          Step 1 – Add photo
        </Typography>
        <Box
          {...getRootProps()}
          sx={{
            border: "dashed 3px #eee",
            borderColor: isDragActive ? "green" : "#eee",
            borderRadius: "5px",
            p: 2,
            textAlign: "center",
            height: 280,
          }}
        >
          <input {...getInputProps()} />
          <CloudUpload sx={{ fontSize: 80 }} />
          <Typography variant="h5">Drop image here</Typography>
        </Box>
      </Grid2>

      {/* Step 2 – only if resizing is enabled */}
      {!disableResize && (
        <Grid2 size={4}>
          {files[0]?.preview && (
            <>
              <Typography variant="overline" color="secondary">
                Step 2 – Resize image
              </Typography>
              <Cropper
                src={files[0].preview}
                style={{ height: 300, width: "90%" }}
                initialAspectRatio={1}
                aspectRatio={1}
                preview=".img-preview"
                guides={false}
                viewMode={1}
                background={false}
                ref={cropperRef}
              />
            </>
          )}
        </Grid2>
      )}

      {/* Preview & upload – always shown once a file is present */}
      <Grid2 sx={{ xs: disableResize ? 6 : 4 }}>
        {files[0]?.preview && (
          <>
            <Typography variant="overline" color="secondary">
              Step {previewStep} – Preview & upload
            </Typography>
            <div
              className="img-preview"
              style={{
                width: 300,
                height: 300,
                overflow: "hidden",
                position: "relative",
                backgroundColor: "#f0f0f0",
              }}
            >
              {disableResize ? (
                <img
                  src={files[0].preview}
                  alt="preview"
                  style={{
                    maxWidth: "100%",
                    maxHeight: "100%",
                    objectFit: "contain",
                    position: "absolute",
                    top: 0,
                    left: 0,
                  }}
                />
              ) : null}
            </div>
            <Button
              sx={{ my: 1, width: 300 }}
              onClick={onCrop}
              variant="contained"
              color="secondary"
              disabled={loading}
            >
              Upload
            </Button>
          </>
        )}
      </Grid2>
    </Grid2>
  );
}
