import { Box, Typography, Avatar, Grid2 } from "@mui/material";
import { getCustomDate } from "../../../lib/util/util";
import { Link } from "react-router";
import { Favorite } from "@mui/icons-material";
import { usePosts } from "../../../lib/hooks/usePosts";
import { useAccount } from "../../../lib/hooks/useAccount";

type Props = {
  post: Post;
};

export default function PostDetailsHeader({ post }: Props) {
  const { updateLike } = usePosts(post.id);
  const { currentUser } = useAccount();
  return (
    <Grid2
      sx={{
        display: "flex",
        flexDirection: "row",
        justifyContent: "space-between",
        alignItems: "flex-end",
        boxSizing: "border-box",
        mb: 2,
      }}
    >
      <Box>
        <Typography variant="h4" sx={{ fontWeight: "bold" }}>
          {post.title}
        </Typography>

        <Box display="flex" alignItems="center" gap={2} mt={1.5}>
          {/* author link */}
          <Box
            component={Link}
            to={`/profiles/${post.authorId}`}
            display="inline-flex"
            alignItems="center"
            gap={0.5}
            sx={{ textDecoration: "none" }}
            onClick={(e) => e.stopPropagation()}
          >
            <Avatar sx={{ height: 20, width: 20 }} src={post.authorImageUrl} />
            <Typography
              fontSize={13}
              sx={{
                textDecoration: "none",
                "&:hover": { textDecoration: "underline" },
              }}
            >
              {post.authorDisplayName}
            </Typography>
          </Box>

          {/* date */}
          <Typography
            fontSize={13}
            sx={{ color: "grey.700", textDecoration: "none" }}
          >
            {getCustomDate(post.datePublished)}
          </Typography>

          {/* like button */}
          <Box
            display="flex"
            alignItems="center"
            gap={0.5}
            sx={{ cursor: "pointer" }}
            onClick={() => updateLike.mutate(post.id)}
          >
            <Favorite fontSize="small" sx={{ color: "#6B6B6B" }} />
            <Typography fontSize="small" sx={{ color: "#6B6B6B" }}>
              {post.numOfLikes}
            </Typography>
          </Box>
          
          {post.authorId === currentUser?.id && (
          <Box
            component={Link}
            to={`/manage/${post.id}`}
            sx={{
              textDecoration: "none",
            }}
            onClick={(e) => e.stopPropagation()}
          >
            <Typography
              fontSize={13}
              sx={{
                color: "grey.700",
                textDecoration: "underline",
                "&:hover": { color: "primary.dark" },
              }}
            >
              Edit Post
            </Typography>
          </Box>
          )}

        </Box>
      </Box>
    </Grid2>
  );
}
