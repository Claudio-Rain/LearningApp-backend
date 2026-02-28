import { useEffect } from "react";
import {
  Box,
  Divider,
  Grid2,
  Typography,
} from "@mui/material";
import { useParams } from "react-router";
import { useProfile } from "../../lib/hooks/useProfile.ts";
import PostCard from "../posts/dashboard/PostCard.tsx";

export default function ProfilePosts() {
  const { id } = useParams();
  const { userPosts, setFilter, loadingUserPosts } = useProfile(id);
 
  useEffect(() => {
    setFilter("future");
  }, [setFilter]);

  return (
    <Box>
      {(!userPosts || userPosts.length === 0) &&
      !loadingUserPosts ? (
        <Typography mt={2}>No posts to show</Typography>
      ) : null}

      <Grid2
        container
        spacing={2}
        display="flex"
        flexDirection="column"
        gap={1}
        sx={{
          marginTop: 2,
          overflow: "auto",
          maxWidth: "44rem",
          margin: 'auto',
        }}
      >
        {userPosts &&
          userPosts.map((post) => (
            <>
              <PostCard key={post.id} post={post} />
              <Divider></Divider>
            </>
          ))}
      </Grid2>
    </Box>
  );
}
