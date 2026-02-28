import { Box, Divider, Typography } from "@mui/material";
import PostCard from "./PostCard";
import { usePosts } from "../../../lib/hooks/usePosts";
import InfiniteScroll from "react-infinite-scroll-component";
import { observer } from "mobx-react-lite";

const PostList = observer(function PostList() {
  const { postsGroup, isLoading, hasNextPage, fetchNextPage } = usePosts();

  if (isLoading) return <Typography>Loading&hellip;</Typography>;
  if (!postsGroup) return <Typography>No posts found</Typography>;

  const posts = postsGroup.pages.flatMap((p) => p.items);

  return (
    <InfiniteScroll
      dataLength={posts.length}
      next={fetchNextPage}
      hasMore={hasNextPage}
      loader={<Typography>Loading&hellip;</Typography>}
      // endMessage={<Typography textAlign="center">You&rsquo;ve seen it all</Typography>}
      scrollThreshold={0.8}
    >
      <Box sx={{ display: "flex", flexDirection: "column", gap: 1 }}>
        {posts.map((post) => (
          <Box key={post.id}>
            <PostCard post={post} />
            <Divider />
          </Box>
        ))}
      </Box>
    </InfiniteScroll>
  );
});

export default PostList;
