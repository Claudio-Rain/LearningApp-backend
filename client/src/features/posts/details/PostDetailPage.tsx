import { Container, Grid2, Typography } from "@mui/material";
import { useParams } from "react-router";
import { usePosts } from "../../../lib/hooks/usePosts";
import PostDetailsHeader from "./PostDetailsHeader";
import PostDetailsInfo from "./PostDetailsInfo";
import PostDetailsChat from "./PostDetailsChat";
import PostDetailsMedia from "./PostDetailsMedia";

export default function PostDetailPage() {
  const { id } = useParams();
  const { post, isLoadingPost } = usePosts(id);

  if (isLoadingPost) return <Typography>Loading...</Typography>;
  if (!post) return <Typography>Post not found</Typography>;

  return (
    <Container sx={{ py: 4 }}>
      <Grid2 container spacing={4}>
        <Grid2 size={12}>
          <PostDetailsHeader post={post} />
        </Grid2>

        {post?.postImageUrl && (
          <Grid2 size={12}>
            <PostDetailsMedia post={post} />
          </Grid2>
        )}

        <Grid2 size={12}>
          <PostDetailsInfo post={post} />
        </Grid2>
        <Grid2 size={12}>
          <PostDetailsChat />
        </Grid2>
      </Grid2>
    </Container>
  );
}
