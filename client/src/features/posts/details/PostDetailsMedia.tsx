import { Box } from "@mui/material";

type Props = {
  post: Post;
};
export default function PostDetailsMedia({ post }: Props) {
  const imageUrl = post?.postImageUrl;
  if (!imageUrl) {
    return null;
  }
  return (
    <Box
      component="img"
      src={imageUrl}
      alt={post?.title || "Post Image"}
      sx={{ width: "100%", borderRadius: 0.5, mt: 1 }}
    />
  );
}