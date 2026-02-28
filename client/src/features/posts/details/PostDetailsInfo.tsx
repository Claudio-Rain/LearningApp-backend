import { Box} from "@mui/material";
import parse from "html-react-parser";
import DOMPurify from "dompurify";

type Props = {
  post: Post;
};

export default function PostDetailsInfo({ post }: Props) {
  const sanitizedHtml = DOMPurify.sanitize(post.content);

  return (
     <Box sx={{ overflowX: "auto" }}>
      <Box
        sx={{
          maxWidth: "100%",
          mx: "auto",
          wordBreak: "break-word",
          overflowWrap: "break-word",
        }}
      >
        {parse(sanitizedHtml)}
      </Box>
    </Box>
  );
}
